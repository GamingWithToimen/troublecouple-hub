using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Analytics;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Live;

[Collection(DatabaseCollection.Name)]
public sealed class PollerAndSnapshotTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Streams = "GET api.twitch.tv/helix/streams";
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE channel_daily_stats, stream_viewer_samples, stream_stats, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        (await _factory.CreateSignedInClientAsync()).Dispose();
        _factory.Services.GetRequiredService<LiveTracker>().SetOffline();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task Live(Func<LiveStreamService, Task> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<LiveStreamService>());
    }

    private static string LiveJson(int viewers) =>
        $$"""{"data":[{"id":"40000011","title":"Live","game_id":"","game_name":"","started_at":"2026-11-28T13:40:00Z","viewer_count":{{viewers}}}]}""";

    [Fact]
    public async Task Each_minute_records_viewers_and_that_minute_s_chat()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson(120));
        await Live(l => l.ReconcileAsync(CancellationToken.None));
        var tracker = _factory.Services.GetRequiredService<LiveTracker>();
        tracker.AddChatMessage();
        tracker.AddChatMessage();

        await Live(l => l.RecordSampleAsync(CancellationToken.None));
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson(180));
        await Live(l => l.RecordSampleAsync(CancellationToken.None));

        var samples = await Db(c => c.ViewerSamples.AsNoTracking().OrderBy(s => s.SampledAt).ToListAsync());
        samples.Select(s => (s.ViewerCount, s.ChatMessages)).ShouldBe([(120, 2), (180, 0)]);
        tracker.Current!.Viewers.ShouldBe(180);
    }

    [Fact]
    public async Task When_twitch_says_offline_the_poller_ends_the_stream()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson(120));
        await Live(l => l.ReconcileAsync(CancellationToken.None));
        _factory.Twitch.On(Streams, HttpStatusCode.OK, """{"data":[]}""");

        await Live(l => l.RecordSampleAsync(CancellationToken.None));

        (await Db(c => c.Streams.AsNoTracking().SingleAsync())).Status.ShouldBe(BroadcastStatuses.Ended);
        (await Db(c => c.StreamStats.AsNoTracking().SingleAsync())).PeakViewers.ShouldBe(0);
    }

    [Fact]
    public async Task The_daily_snapshot_records_totals_and_the_day_s_gain()
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/channels/followers", HttpStatusCode.OK, """{"total":1200}""")
                       .On("GET api.twitch.tv/helix/subscriptions", HttpStatusCode.OK, """{"total":40}""");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DailySnapshotService>().SnapshotAsync(new DateOnly(2026, 11, 27), CancellationToken.None);
        }

        _factory.Twitch.On("GET api.twitch.tv/helix/channels/followers", HttpStatusCode.OK, """{"total":1212}""");
        await Db(async c =>
        {
            // A stream on 28 Nov (Amsterdam) of 195 minutes counts as minutes streamed that day.
            var s = Broadcast.FromTwitchBroadcast("1", "x", new DateTimeOffset(2026, 11, 28, 19, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(195), await c.Users.Select(u => u.Id).SingleAsync());
            c.Streams.Add(s);
            return await c.SaveChangesAsync();
        });
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DailySnapshotService>().SnapshotAsync(new DateOnly(2026, 11, 28), CancellationToken.None);
        }

        var days = await Db(c => c.ChannelDailyStats.AsNoTracking().OrderBy(d => d.Date).ToListAsync());
        days.Select(d => (d.FollowersTotal, d.FollowersGained, d.MinutesStreamed)).ShouldBe([(1200, 0, 0), (1212, 12, 195)]);
    }

    [Fact]
    public async Task A_snapshot_for_the_same_day_is_replaced_not_duplicated()
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/channels/followers", HttpStatusCode.OK, """{"total":1200}""")
                       .On("GET api.twitch.tv/helix/subscriptions", HttpStatusCode.OK, """{"total":40}""");
        for (var i = 0; i < 2; i++)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DailySnapshotService>().SnapshotAsync(new DateOnly(2026, 11, 27), CancellationToken.None);
        }

        (await Db(c => c.ChannelDailyStats.CountAsync())).ShouldBe(1);
    }
}
