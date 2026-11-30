using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Community;
using TroubleCouple.Application.Discord;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Community;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Twitch;

namespace TroubleCouple.Api.IntegrationTests.Community;

/// <summary>EventSub and Discord events keep members and the activity feed current between syncs.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CommunityIngestTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory);
        _factory.Services.GetRequiredService<LiveTracker>().SetOffline();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private TwitchEventSubService EventSub => _factory.Services.GetRequiredService<TwitchEventSubService>();

    private static string Notification(string id, string type, string eventJson) =>
        "{\"metadata\":{\"message_id\":\"" + id + "\",\"message_type\":\"notification\",\"message_timestamp\":\"2026-11-28T14:03:00Z\",\"subscription_type\":\"" + type
        + "\"},\"payload\":{\"subscription\":{\"type\":\"" + type + "\"},\"event\":" + eventJson + "}}";

    private Task Send(string id, string type, string eventJson) => EventSub.HandleMessageAsync(Notification(id, type, eventJson), CancellationToken.None);

    private Task<List<ActivityEvent>> Activity() => Db(c => c.ActivityEvents.AsNoTracking().OrderBy(a => a.OccurredAt).ToListAsync());

    private Task<CommunityMember> Member(string login) => Db(c => c.CommunityMembers.AsNoTracking().SingleAsync(m => m.TwitchLogin == login));

    private const string Follow = """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9","broadcaster_user_id":"1000001","followed_at":"2026-11-28T14:05:00Z"}""";

    [Fact]
    public async Task A_malformed_community_event_is_logged_and_does_not_end_the_eventsub_session()
    {
        // A follow without user_id used to throw out of HandleMessageAsync, which drops the socket and every event in the gap.
        await Should.NotThrowAsync(() => Send("bad1", "channel.follow", """{"user_login":"ghost","broadcaster_user_id":"1000001","followed_at":"2026-11-28T14:05:00Z"}"""));

        await Send("f2", "channel.follow", Follow);
        (await Member("viewer9")).FollowedAt.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_member_created_by_another_job_meanwhile_is_retried_not_lost()
    {
        var now = DateTimeOffset.Parse("2026-11-28T14:05:00Z");
        var attempts = 0;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var ctx = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await CommunityMembers.SaveRetryingConflictAsync(ctx, async ct =>
            {
                attempts++;
                var m = await CommunityMembers.TwitchAsync(ctx, "77", "racer", "Racer", now, ct);
                m.AddWatchMinutes(5);
                if (attempts == 1)
                {
                    // The chatter sample and a follow both find no row and both insert it.
                    await Db(async c =>
                    {
                        c.CommunityMembers.Add(CommunityMember.FromTwitch("77", "racer", "Racer", now));
                        return await c.SaveChangesAsync();
                    });
                }

                await ctx.SaveChangesAsync(ct);
            }, CancellationToken.None);
        }

        attempts.ShouldBe(2);
        var row = await Member("racer");
        row.WatchMinutesEstimate.ShouldBe(5);
        (await Db(c => c.CommunityMembers.CountAsync(m => m.TwitchUserId == "77"))).ShouldBe(1);
    }

    [Fact]
    public async Task A_follow_event_creates_a_member_and_one_activity_even_when_delivered_twice()
    {
        await Send("f1", "channel.follow", Follow);
        await Send("f1", "channel.follow", Follow);
        // After a restart the in-memory dedupe is gone; the database still knows the message.
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            using var doc = JsonDocument.Parse(Follow);
            await scope.ServiceProvider.GetRequiredService<CommunityEventIngest>().HandleAsync("channel.follow", doc.RootElement, "f1", CancellationToken.None);
        }

        var activity = (await Activity()).Single();
        activity.Type.ShouldBe(ActivityTypes.Follow);
        activity.ActorName.ShouldBe("Viewer9");
        activity.OccurredAt.ShouldBe(new DateTimeOffset(2026, 11, 28, 14, 5, 0, TimeSpan.Zero));
        var member = await Member("viewer9");
        member.FollowedAt.ShouldBe(activity.OccurredAt);
        activity.MemberId.ShouldBe(member.Id);
    }

    [Fact]
    public async Task A_new_sub_is_activity_and_makes_a_subscriber()
    {
        await Send("s1", "channel.subscribe", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9","tier":"1000","is_gift":false}""");

        (await Activity()).Single().Type.ShouldBe(ActivityTypes.Subscribe);
        (await Member("viewer9")).IsSubscriber.ShouldBeTrue();
    }

    [Fact]
    public async Task A_resub_records_the_months()
    {
        await Send("r1", "channel.subscription.message", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9","tier":"1000","cumulative_months":14,"message":{"text":"hi"}}""");

        var a = (await Activity()).Single();
        a.Type.ShouldBe(ActivityTypes.Resubscribe);
        JsonDocument.Parse(a.Data).RootElement.GetProperty("months").GetInt32().ShouldBe(14);
        a.Data.ShouldNotContain("hi");
        (await Member("viewer9")).SubMonths.ShouldBe(14);
    }

    [Fact]
    public async Task A_gift_records_the_count()
    {
        await Send("g1", "channel.subscription.gift", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9","total":5,"tier":"1000","is_anonymous":false}""");
        await Send("g2", "channel.subscription.gift", """{"user_id":null,"user_login":null,"user_name":null,"total":2,"tier":"1000","is_anonymous":true}""");

        var gifts = await Activity();
        gifts.Count.ShouldBe(2);
        JsonDocument.Parse(gifts[0].Data).RootElement.GetProperty("count").GetInt32().ShouldBe(5);
        gifts.ShouldContain(g => g.ActorName == "Anonymous" && g.MemberId == null);
    }

    [Fact]
    public async Task An_incoming_raid_records_the_viewers()
    {
        await Send("raid1", "channel.raid",
            $$"""{"from_broadcaster_user_id":"77","from_broadcaster_user_login":"cozycrew","from_broadcaster_user_name":"CozyCrew","to_broadcaster_user_id":"{{HubFactory.OwnerTwitchUserId}}","to_broadcaster_user_login":"troublecouple","viewers":42}""");

        var raid = (await Activity()).Single();
        raid.Type.ShouldBe(ActivityTypes.Raid);
        raid.ActorName.ShouldBe("CozyCrew");
        JsonDocument.Parse(raid.Data).RootElement.GetProperty("viewers").GetInt32().ShouldBe(42);
        // An outgoing raid is not community activity (it goes to Discord, Phase 7).
        await Send("raid2", "channel.raid",
            $$"""{"from_broadcaster_user_id":"{{HubFactory.OwnerTwitchUserId}}","from_broadcaster_user_login":"troublecouple","from_broadcaster_user_name":"TroubleCouple","to_broadcaster_user_id":"77","to_broadcaster_user_login":"cozycrew","to_broadcaster_user_name":"CozyCrew","viewers":30}""");
        (await Activity()).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Vip_and_moderator_changes_update_the_member()
    {
        await Send("v1", "channel.vip.add", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9"}""");
        await Send("m1", "channel.moderator.add", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9"}""");
        (await Member("viewer9")).DisplayRole.ShouldBe(MemberRoles.Mod);

        await Send("m2", "channel.moderator.remove", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9"}""");
        (await Member("viewer9")).DisplayRole.ShouldBe(MemberRoles.Vip);
        await Send("v2", "channel.vip.remove", """{"user_id":"9","user_login":"viewer9","user_name":"Viewer9"}""");
        (await Member("viewer9")).IsVip.ShouldBeFalse();
    }

    [Fact]
    public async Task Chat_messages_count_per_member_without_text()
    {
        await Send("c1", "channel.chat.message", """{"message_id":"x1","chatter_user_id":"9","chatter_user_login":"viewer9","chatter_user_name":"Viewer9","message":{"text":"hello"}}""");
        await Send("c2", "channel.chat.message", """{"message_id":"x2","chatter_user_id":"9","chatter_user_login":"viewer9","chatter_user_name":"Viewer9","message":{"text":"gg"}}""");
        await Send("c3", "channel.chat.message", """{"message_id":"x3","chatter_user_id":"1000001","chatter_user_login":"troublecouple","chatter_user_name":"TroubleCouple","message":{"text":"welcome"}}""");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<CommunityChatCounter>().FlushAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), CancellationToken.None);
        }

        var m = await Member("viewer9");
        m.ChatMessageCount.ShouldBe(2);
        m.FirstChatAt.ShouldNotBeNull();
        (await Db(c => c.CommunityMembers.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Chatter_samples_add_five_minutes()
    {
        var tracker = _factory.Services.GetRequiredService<LiveTracker>();
        tracker.SetLive(new LiveState(Guid.NewGuid(), "40000011", _factory.Clock.GetUtcNow(), "Live", null, null, 10, 0));
        _factory.Twitch.On(CommunitySeed.Chatters, HttpStatusCode.OK,
            $$"""{"data":[{"user_id":"9","user_login":"viewer9","user_name":"Viewer9"},{"user_id":"{{HubFactory.OwnerTwitchUserId}}","user_login":"troublecouple","user_name":"TroubleCouple"}],"pagination":{},"total":2}""");

        for (var i = 0; i < 2; i++)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ChatterSampler>().SampleAsync(CancellationToken.None);
        }

        (await Member("viewer9")).WatchMinutesEstimate.ShouldBe(10);
        (await Db(c => c.CommunityMembers.CountAsync())).ShouldBe(1);

        tracker.SetOffline();
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ChatterSampler>().SampleAsync(CancellationToken.None);
        }

        (await Member("viewer9")).WatchMinutesEstimate.ShouldBe(10);
    }

    [Fact]
    public async Task A_discord_join_is_activity()
    {
        await DiscordSeed.ConnectAsync(_factory);
        var joined = new MemberJoined("555", "nightowl", _factory.Clock.GetUtcNow()) { GuildId = DiscordSeed.GuildId };
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DiscordEventHandler>().HandleAsync(joined, CancellationToken.None);
        }

        var a = (await Activity()).Single();
        a.Type.ShouldBe(ActivityTypes.DiscordJoin);
        a.ActorName.ShouldBe("nightowl");
        var m = await Db(c => c.CommunityMembers.AsNoTracking().SingleAsync());
        m.DiscordUserId.ShouldBe("555");
        a.MemberId.ShouldBe(m.Id);
    }

    [Fact]
    public async Task A_join_and_the_sync_store_the_same_discord_username()
    {
        await DiscordSeed.ConnectAsync(_factory);
        var joined = new MemberJoined("555", "Night Owl", _factory.Clock.GetUtcNow()) { GuildId = DiscordSeed.GuildId, Username = "nightowl" };
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<DiscordEventHandler>().HandleAsync(joined, CancellationToken.None);
        }

        (await Db(c => c.CommunityMembers.AsNoTracking().SingleAsync())).DiscordUsername.ShouldBe("nightowl");
        (await Activity()).Single().ActorName.ShouldBe("Night Owl");
    }
}
