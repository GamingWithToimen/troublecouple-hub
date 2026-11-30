using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Twitch;

namespace TroubleCouple.Api.IntegrationTests.Live;

[Collection(DatabaseCollection.Name)]
public sealed class EventSubTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Subscriptions = "POST api.twitch.tv/helix/eventsub/subscriptions";
    private const string Streams = "GET api.twitch.tv/helix/streams";
    private HubFactory _factory = null!;

    // Clock: 28 Nov 13:50 UTC. The planned stream starts at 14:00 UTC (15:00 Amsterdam).
    private DateTimeOffset Planned => _factory.Clock.GetUtcNow().AddMinutes(10);

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE stream_viewer_samples, stream_stats, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
        (await _factory.CreateSignedInClientAsync()).Dispose();
        _factory.Services.GetRequiredService<LiveTracker>().SetOffline();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private TwitchEventSubService EventSub => _factory.Services.GetRequiredService<TwitchEventSubService>();

    private LiveTracker Tracker => _factory.Services.GetRequiredService<LiveTracker>();

    private static string Notification(string id, string type, string eventJson) =>
        "{\"metadata\":{\"message_id\":\"" + id + "\",\"message_type\":\"notification\",\"message_timestamp\":\"2026-11-28T14:03:00Z\",\"subscription_type\":\"" + type
        + "\"},\"payload\":{\"subscription\":{\"type\":\"" + type + "\"},\"event\":" + eventJson + "}}";

    private string Online(string messageId = "m1") =>
        Notification(messageId, "stream.online", $$"""{"id":"40000011","broadcaster_user_id":"{{HubFactory.OwnerTwitchUserId}}","type":"live","started_at":"2026-11-28T14:03:00Z"}""");

    private const string LiveJson = """{"data":[{"id":"40000011","title":"Lethal with chat","game_id":"1234","game_name":"Lethal Company","started_at":"2026-11-28T14:03:00Z","viewer_count":120}]}""";
    private const string GameJson = """{"data":[{"id":"1234","name":"Lethal Company","box_art_url":"https://x/1234-{width}x{height}.jpg"}]}""";

    private Task<Guid> PlanStream() => Db(async c =>
    {
        var category = Category.Create("1234", "Lethal Company", "", _factory.Clock.GetUtcNow());
        c.Categories.Add(category);
        var s = Broadcast.Create(new BroadcastDetails("Planned Lethal", category.Id, Planned, 180, "", [], true), BroadcastStatuses.Scheduled, await c.Users.Select(u => u.Id).SingleAsync(), _factory.Clock.GetUtcNow());
        c.Streams.Add(s);
        await c.SaveChangesAsync();
        return s.Id;
    });

    [Fact]
    public async Task The_welcome_subscribes_to_the_community_events()
    {
        _factory.Twitch.On(Subscriptions, HttpStatusCode.Accepted).On(Streams, HttpStatusCode.OK, """{"data":[]}""");

        await EventSub.HandleMessageAsync("""{"metadata":{"message_id":"w1","message_type":"session_welcome"},"payload":{"session":{"id":"session-1","keepalive_timeout_seconds":10}}}""", CancellationToken.None);

        var types = _factory.Twitch.Calls.Where(c => c.Route == Subscriptions).Select(c => System.Text.Json.JsonDocument.Parse(c.Body!).RootElement.GetProperty("type").GetString()).ToList();
        types.ShouldBe([
            "stream.online", "stream.offline", "channel.update", "channel.follow", "channel.chat.message", "channel.raid", "channel.raid", "channel.subscribe",
            "channel.subscription.message", "channel.subscription.gift", "channel.vip.add", "channel.vip.remove", "channel.moderator.add", "channel.moderator.remove",
            "automod.message.hold", "automod.message.update"], ignoreOrder: true);
        _factory.Twitch.Calls.Where(c => c.Route == Subscriptions).ShouldContain(c => c.Body!.Contains("\"to_broadcaster_user_id\":\"" + HubFactory.OwnerTwitchUserId + "\""));
        _factory.Twitch.Calls.ShouldContain(c => c.Route == Streams);
        EventSub.KeepaliveTimeout.ShouldBe(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Going_live_completes_the_planned_stream()
    {
        var planned = await PlanStream();
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson);

        await EventSub.HandleMessageAsync(Online(), CancellationToken.None);

        var stream = await Db(c => c.Streams.AsNoTracking().SingleAsync());
        stream.Id.ShouldBe(planned);
        stream.Status.ShouldBe(BroadcastStatuses.Live);
        stream.TwitchStreamId.ShouldBe("40000011");
        Tracker.Current!.StreamId.ShouldBe(planned);
    }

    [Fact]
    public async Task An_unplanned_stream_is_recorded_with_its_twitch_title_and_game()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson).On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, GameJson);

        await EventSub.HandleMessageAsync(Online(), CancellationToken.None);

        var stream = await Db(c => c.Streams.AsNoTracking().SingleAsync());
        stream.Status.ShouldBe(BroadcastStatuses.Live);
        stream.Title.ShouldBe("Lethal with chat");
        (await Db(c => c.Categories.AsNoTracking().SingleAsync(x => x.Id == stream.CategoryId))).Name.ShouldBe("Lethal Company");
    }

    [Fact]
    public async Task Duplicate_notifications_are_ignored()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson).On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, GameJson);

        await EventSub.HandleMessageAsync(Online("same"), CancellationToken.None);
        await EventSub.HandleMessageAsync(Online("same"), CancellationToken.None);
        await EventSub.HandleMessageAsync(Online("other-id-same-stream"), CancellationToken.None);

        (await Db(c => c.Streams.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Restart_during_a_stream_resumes_the_same_stream()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson).On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, GameJson);
        await EventSub.HandleMessageAsync(Online(), CancellationToken.None);
        var before = await Db(c => c.Streams.AsNoTracking().SingleAsync());
        Tracker.SetOffline(); // the process restarted: memory is empty

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<LiveStreamService>().ReconcileAsync(CancellationToken.None);
        }

        (await Db(c => c.Streams.CountAsync())).ShouldBe(1);
        Tracker.Current!.StreamId.ShouldBe(before.Id);
    }

    [Fact]
    public async Task Follows_and_chat_messages_are_counted_not_stored()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson).On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, GameJson);
        await EventSub.HandleMessageAsync(Online(), CancellationToken.None);

        await EventSub.HandleMessageAsync(Notification("f1", "channel.follow", """{"user_id":"9","user_login":"viewer9","followed_at":"2026-11-28T14:05:00Z"}"""), CancellationToken.None);
        await EventSub.HandleMessageAsync(Notification("c1", "channel.chat.message", """{"message_id":"x1","chatter_user_login":"viewer9","message":{"text":"hello"}}"""), CancellationToken.None);
        await EventSub.HandleMessageAsync(Notification("c2", "channel.chat.message", """{"message_id":"x2","chatter_user_login":"viewer9","message":{"text":"gg"}}"""), CancellationToken.None);

        Tracker.Current!.FollowsThisStream.ShouldBe(1);
        Tracker.TakeChatCount().ShouldBe(2);
        Tracker.TakeChatCount().ShouldBe(0);
    }

    [Fact]
    public async Task Going_offline_ends_the_stream_and_computes_its_stats()
    {
        _factory.Twitch.On(Streams, HttpStatusCode.OK, LiveJson).On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, GameJson);
        await EventSub.HandleMessageAsync(Online(), CancellationToken.None);
        var streamId = Tracker.Current!.StreamId;
        await Db(async c =>
        {
            var start = new DateTimeOffset(2026, 11, 28, 14, 3, 0, TimeSpan.Zero);
            c.ViewerSamples.AddRange(ViewerSample.Record(streamId, start, 100, 5, null), ViewerSample.Record(streamId, start.AddMinutes(1), 300, 7, null));
            return await c.SaveChangesAsync();
        });
        await EventSub.HandleMessageAsync(Notification("f1", "channel.follow", """{"user_id":"9"}"""), CancellationToken.None);
        _factory.Clock.Advance(TimeSpan.FromHours(3));

        await EventSub.HandleMessageAsync(Notification("off", "stream.offline", $$"""{"broadcaster_user_id":"{{HubFactory.OwnerTwitchUserId}}"}"""), CancellationToken.None);

        (await Db(c => c.Streams.AsNoTracking().SingleAsync())).Status.ShouldBe(BroadcastStatuses.Ended);
        var stats = await Db(c => c.StreamStats.AsNoTracking().SingleAsync());
        stats.AvgViewers.ShouldBe(200m);
        stats.PeakViewers.ShouldBe(300);
        stats.ChatMessages.ShouldBe(12);
        stats.FollowersGained.ShouldBe(1);
        Tracker.Current.ShouldBeNull();
    }
}
