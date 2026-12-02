using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Clips;

[Collection(DatabaseCollection.Name)]
public sealed class ClipSyncTests(PostgresFixture db) : IAsyncLifetime
{
    private const string ClipsRoute = "GET api.twitch.tv/helix/clips";
    private const string VideosRoute = "GET api.twitch.tv/helix/videos";
    private const string GamesRoute = "GET api.twitch.tv/helix/games";
    private HubFactory _factory = null!;

    /// <summary>Records what the sync pushes instead of sending it over SignalR.</summary>
    private sealed class RecordingNotifier : ILiveNotifier
    {
        public List<(int Added, string? Title, string? CreatorName)> ClipPushes { get; } = [];

        public Task LiveStatusChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task LiveStatsAsync(LiveState state, int chatPerMinute, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StreamSyncChangedAsync(Guid streamId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CommunityChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SessionsChangedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task NotificationAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ClipsChangedAsync(int added, string? title, string? creatorName, CancellationToken cancellationToken)
        {
            ClipPushes.Add((added, title, creatorName));
            return Task.CompletedTask;
        }
    }

    private readonly RecordingNotifier _notifier = new();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE clips, stream_stats, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        (await _factory.CreateSignedInClientAsync()).Dispose();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task<T> Sync<T>(Func<ClipSyncService, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        return await work(new ClipSyncService(sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ITwitchApi>(), _factory.Clock, _notifier, sp.GetRequiredService<TroubleCouple.Application.Discord.DiscordNotificationService>()));
    }

    private static string Clip(string id, string createdAt, int views, string gameId = "1234", string title = "Quota or divorce") =>
        "{\"id\":\"" + id + "\",\"url\":\"https://clips.twitch.tv/" + id + "\",\"creator_name\":\"pixelpanda_\",\"video_id\":\"2201\",\"game_id\":\"" + gameId
        + "\",\"title\":\"" + title + "\",\"view_count\":" + views + ",\"created_at\":\"" + createdAt + "\",\"thumbnail_url\":\"https://clips.test/" + id + ".jpg\",\"duration\":28.4}";

    private static string Page(params string[] clips) => "{\"data\":[" + string.Join(",", clips) + "],\"pagination\":{}}";

    /// <summary>A stream that ran 27 Nov 19:00–22:00 UTC with the Lethal Company category.</summary>
    private Task<(Guid Stream, Guid Category)> SeedAsync() => Db(async c =>
    {
        var category = Category.Create("1234", "Lethal Company", "", _factory.Clock.GetUtcNow());
        c.Categories.Add(category);
        var stream = Broadcast.FromTwitchBroadcast("40000011", "Lethal with chat", new DateTimeOffset(2026, 11, 27, 19, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(3), await c.Users.Select(u => u.Id).SingleAsync());
        c.Streams.Add(stream);
        await c.SaveChangesAsync();
        return (stream.Id, category.Id);
    });

    [Fact]
    public async Task New_clips_arrive_as_processing_linked_to_their_stream_and_game()
    {
        var (stream, category) = await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 12), Clip("B", "2026-11-28T10:00:00Z", 3, gameId: "5555")))
            .On(GamesRoute, HttpStatusCode.OK, """{"data":[{"id":"5555","name":"Phasmophobia","box_art_url":"https://x/5555-{width}x{height}.jpg"}]}""");

        var result = await Sync(s => s.SyncRecentAsync(CancellationToken.None));

        result.ShouldBe(new ClipSyncResult(2, 0));
        var clips = await Db(c => c.Clips.AsNoTracking().OrderBy(x => x.TwitchId).ToListAsync());
        clips.ShouldAllBe(x => x.HubStatus == ClipStatuses.Processing && x.Kind == ClipKinds.Clip);
        clips[0].StreamId.ShouldBe(stream);
        clips[0].CategoryId.ShouldBe(category);
        clips[0].GameName.ShouldBe("Lethal Company");
        clips[0].DurationSec.ShouldBe(28);
        clips[1].StreamId.ShouldBeNull();
        clips[1].GameName.ShouldBe("Phasmophobia");
        (await Db(c => c.Categories.CountAsync())).ShouldBe(2);
        var query = _factory.Twitch.Calls.First(c => c.Route == ClipsRoute).Query;
        query.ShouldContain("started_at=2026-11-26T13%3A50%3A00Z"); // 48 hours back
    }

    [Fact]
    public async Task Resync_updates_views_but_keeps_the_review_status()
    {
        await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 12)));
        await Sync(s => s.SyncRecentAsync(CancellationToken.None));
        await Db(async c =>
        {
            (await c.Clips.SingleAsync()).SetStatus(ClipStatuses.Published);
            return await c.SaveChangesAsync();
        });
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 40, title: "Quota or divorce!")));

        var result = await Sync(s => s.SyncRecentAsync(CancellationToken.None));

        result.ShouldBe(new ClipSyncResult(0, 1));
        var clip = await Db(c => c.Clips.AsNoTracking().SingleAsync());
        clip.HubStatus.ShouldBe(ClipStatuses.Published);
        clip.ViewCount.ShouldBe(40);
        clip.Title.ShouldBe("Quota or divorce!");
    }

    [Fact]
    public async Task Refresh_keeps_clips_twitch_no_longer_returns()
    {
        await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 12), Clip("B", "2026-11-27T21:00:00Z", 5)));
        await Sync(s => s.SyncRecentAsync(CancellationToken.None));
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 30)));

        await Sync(async s =>
        {
            await s.RefreshViewsAsync(includeOlderThan30Days: false, CancellationToken.None);
            return 0;
        });

        var clips = await Db(c => c.Clips.AsNoTracking().OrderBy(x => x.TwitchId).ToListAsync());
        clips.Count.ShouldBe(2);
        clips[0].ViewCount.ShouldBe(30);
        clips[1].ViewCount.ShouldBe(5);
        _factory.Twitch.Calls.Last(c => c.Route == ClipsRoute).Query.ShouldBe("?id=A&id=B");
    }

    [Fact]
    public async Task Highlights_are_stored_as_kind_highlight()
    {
        await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page())
            .On(VideosRoute, HttpStatusCode.OK, """{"data":[{"id":"777","title":"Best of November","created_at":"2026-11-27T23:00:00Z","duration":"12m3s","view_count":40,"thumbnail_url":"https://vod.test/%{width}x%{height}.jpg","url":"https://www.twitch.tv/videos/777","type":"highlight"}],"pagination":{}}""");

        var result = await Sync(s => s.SyncHighlightsAsync(CancellationToken.None));

        result.Added.ShouldBe(1);
        var highlight = await Db(c => c.Clips.AsNoTracking().SingleAsync());
        highlight.Kind.ShouldBe(ClipKinds.Highlight);
        highlight.TwitchId.ShouldBe("777");
        highlight.VideoId.ShouldBe("777");
        highlight.DurationSec.ShouldBe(723);
        highlight.CreatorName.ShouldBe("TroubleCouple");
        highlight.HubStatus.ShouldBe(ClipStatuses.Processing);
    }

    [Fact]
    public async Task New_clips_are_pushed_once()
    {
        await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 12), Clip("B", "2026-11-28T10:00:00Z", 3)));

        await Sync(s => s.SyncRecentAsync(CancellationToken.None));
        await Sync(s => s.SyncRecentAsync(CancellationToken.None));

        _notifier.ClipPushes.ShouldHaveSingleItem().Added.ShouldBe(2);
    }

    [Fact]
    public async Task A_clip_twitch_returns_twice_is_stored_once()
    {
        await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 12), Clip("A", "2026-11-27T20:30:00Z", 13)));

        var result = await Sync(s => s.SyncRecentAsync(CancellationToken.None));

        result.Added.ShouldBe(1);
        (await Db(c => c.Clips.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task A_failing_sync_is_logged_and_the_job_keeps_running()
    {
        var job = ActivatorUtilities.CreateInstance<TroubleCouple.Infrastructure.Jobs.ClipJobs>(_factory.Services);

        var ok = await job.RunSafelyAsync("clips", _ => throw new InvalidOperationException("database blip"), CancellationToken.None);

        ok.ShouldBeFalse();
    }

    [Fact]
    public async Task Importing_the_whole_channel_brings_older_clips_in_as_published_and_keeps_known_ones()
    {
        await SeedAsync();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("A", "2026-11-27T20:30:00Z", 12)));
        await Sync(s => s.SyncRecentAsync(CancellationToken.None));
        _notifier.ClipPushes.Clear();
        _factory.Twitch.On(ClipsRoute, HttpStatusCode.OK, Page(Clip("OLD", "2025-06-01T20:00:00Z", 900), Clip("A", "2026-11-27T20:30:00Z", 15), Clip("NEW", "2026-11-28T12:00:00Z", 2)));

        var result = await Sync(s => s.ImportChannelAsync(CancellationToken.None));

        result.ShouldBe(new ClipSyncResult(2, 1));
        var clips = await Db(c => c.Clips.AsNoTracking().ToDictionaryAsync(x => x.TwitchId));
        clips["OLD"].HubStatus.ShouldBe(ClipStatuses.Published); // already public on Twitch for months
        clips["NEW"].HubStatus.ShouldBe(ClipStatuses.Processing); // inside the 48 h window: reviewed like any new clip
        clips["A"].HubStatus.ShouldBe(ClipStatuses.Processing); // known: status untouched
        clips["A"].ViewCount.ShouldBe(15);
        _notifier.ClipPushes.ShouldBeEmpty();
        _factory.Twitch.Calls.Last(c => c.Route == ClipsRoute).Query.ShouldNotContain("started_at");
    }
}
