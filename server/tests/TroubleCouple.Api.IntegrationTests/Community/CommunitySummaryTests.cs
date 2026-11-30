using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Community;

/// <summary>KPI tiles, moderation tiles and the activity feed. Test clock: Sat 28 Nov 2026 13:50 UTC.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CommunitySummaryTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task Db(Action<AppDbContext> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var c = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        work(c);
        await c.SaveChangesAsync();
    }

    private async Task<JsonElement> Get(string url)
    {
        using var response = await _client.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).Clone();
    }

    private CommunityMember Member(string id, Action<CommunityMember> shape)
    {
        var m = CommunityMember.FromTwitch(id, $"viewer{id}", $"viewer{id}", Now.AddDays(-60));
        shape(m);
        return m;
    }

    [Fact]
    public async Task Kpis_count_this_month_and_this_week()
    {
        await DiscordSeed.ConnectAsync(_factory);
        await Db(c =>
        {
            c.CommunityMembers.AddRange(
                Member("1", m => m.SetFollowed(Now.AddYears(-1))),
                Member("2", m => { m.SetFollowed(Now.AddDays(-3)); m.SetSubscription(true, "1000", 1); }),
                Member("3", m => m.SetSubscription(true, "1000", 5)));
            c.ActivityEvents.AddRange(
                ActivityEvent.Create(ActivityTypes.Follow, null, "a", null, Now.AddDays(-3), "f1"),
                ActivityEvent.Create(ActivityTypes.Follow, null, "b", null, Now.AddMonths(-1), "f2"),
                ActivityEvent.Create(ActivityTypes.Subscribe, null, "c", null, Now.AddDays(-1), "s1"));
            c.DiscordDailyStats.AddRange(
                new DiscordDailyStats { Date = new DateOnly(2026, 11, 27), Joins = 4 },
                new DiscordDailyStats { Date = new DateOnly(2026, 11, 10), Joins = 9 });
        });

        var s = await Get("/api/community/summary");

        (s.GetProperty("followers").GetProperty("total").GetInt32(), s.GetProperty("followers").GetProperty("thisMonth").GetInt32()).ShouldBe((2, 1));
        (s.GetProperty("subscribers").GetProperty("total").GetInt32(), s.GetProperty("subscribers").GetProperty("thisMonth").GetInt32()).ShouldBe((2, 1));
        var discord = s.GetProperty("discord");
        (discord.GetProperty("connected").GetBoolean(), discord.GetProperty("members").GetInt32(), discord.GetProperty("thisWeek").GetInt32()).ShouldBe((true, 3184, 4));
    }

    [Fact]
    public async Task Discord_shows_not_connected()
    {
        (await Get("/api/community/summary")).GetProperty("discord").GetProperty("connected").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Active_chatters_count_the_last_thirty_days()
    {
        await Db(c => c.CommunityMembers.AddRange(
            Member("1", m => m.RecordChat(3, Now.AddDays(-2))),           // new this month
            Member("2", m => { m.RecordChat(1, Now.AddDays(-50)); m.RecordChat(1, Now.AddDays(-20)); }),
            Member("3", m => { m.RecordChat(1, Now.AddDays(-45)); m.Seen(Now); }), // lurking now, last chat too old
            Member("4", m => m.AddWatchMinutes(30))));

        var chatters = (await Get("/api/community/summary")).GetProperty("activeChatters");

        (chatters.GetProperty("total").GetInt32(), chatters.GetProperty("newThisMonth").GetInt32()).ShouldBe((2, 1));
    }

    [Fact]
    public async Task Moderation_tiles_add_discord_automod_blocks()
    {
        await Db(c =>
        {
            c.ModerationActions.AddRange(
                ModerationAction.Record(null, ModerationPlatforms.Twitch, ModerationActions.Timeout, 600, null, null, Now.AddDays(-1), ModerationResults.Succeeded),
                ModerationAction.Record(null, ModerationPlatforms.Twitch, ModerationActions.MessageDeny, 600, null, null, Now.AddDays(-2), ModerationResults.Succeeded),
                ModerationAction.Record(null, ModerationPlatforms.Twitch, ModerationActions.Timeout, 600, null, null, Now.AddDays(-9), ModerationResults.Succeeded),
                ModerationAction.Record(null, ModerationPlatforms.Twitch, ModerationActions.Ban, null, "x", null, Now.AddDays(-1), ModerationResults.Succeeded),
                ModerationAction.Record(null, ModerationPlatforms.Twitch, ModerationActions.Ban, null, "x", null, Now.AddDays(-1), ModerationResults.Failed));
            c.ModerationQueueItems.AddRange(
                ModerationQueueItem.Hold("m1", null, "a", "t", "r", Now.AddDays(-1)),
                ModerationQueueItem.Hold("m2", null, "a", "t", "r", Now.AddDays(-8)));
            c.DiscordDailyStats.AddRange(
                new DiscordDailyStats { Date = new DateOnly(2026, 11, 26), AutomodBlocks = 3 },
                new DiscordDailyStats { Date = new DateOnly(2026, 11, 1), AutomodBlocks = 50 });
        });

        var tiles = await Get("/api/moderation/summary?days=7");

        (tiles.GetProperty("timeouts").GetInt32(), tiles.GetProperty("bans").GetInt32(), tiles.GetProperty("automodHolds").GetInt32()).ShouldBe((2, 1, 4));
    }

    [Fact]
    public async Task Activity_reads_like_the_prototype()
    {
        await Db(c => c.ActivityEvents.AddRange(
            ActivityEvent.Create(ActivityTypes.Follow, null, "PixelPanda_", null, Now.AddMinutes(-60), "a1"),
            ActivityEvent.Create(ActivityTypes.Subscribe, null, "NightOwl", """{"tier":"2000"}""", Now.AddMinutes(-50), "a2"),
            ActivityEvent.Create(ActivityTypes.Resubscribe, null, "Vicky", """{"months":14}""", Now.AddMinutes(-40), "a3"),
            ActivityEvent.Create(ActivityTypes.GiftSubs, null, "Anonymous", """{"count":5}""", Now.AddMinutes(-30), "a4"),
            ActivityEvent.Create(ActivityTypes.Raid, null, "CozyCrew", """{"viewers":42}""", Now.AddMinutes(-20), "a5"),
            ActivityEvent.Create(ActivityTypes.DiscordJoin, null, "dana", null, Now.AddMinutes(-10), "a6")));

        var feed = await Get("/api/activity?limit=5");

        feed.EnumerateArray().Select(a => a.GetProperty("text").GetString()).ShouldBe([
            "dana joined the Discord", "CozyCrew raided with 42 viewers", "Anonymous gifted 5 subs", "Vicky resubscribed for 14 months", "NightOwl subscribed (Tier 2)"]);
        feed[0].GetProperty("actor").GetString().ShouldBe("dana");
        feed[0].GetProperty("type").GetString().ShouldBe("discord_join");
        (await Get("/api/activity?limit=500")).GetArrayLength().ShouldBe(6);
    }
}
