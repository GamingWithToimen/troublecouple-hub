using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Community;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Notifications;
using TroubleCouple.Application.Sessions;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Domain.Users;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Infrastructure.Twitch;

namespace TroubleCouple.Api.IntegrationTests.Notifications;

/// <summary>Every event of the matrix raises its notification, once.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class NotificationEventsTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory, discord: true);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private async Task<T> Scoped<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    private Task<T> Db<T>(Func<AppDbContext, Task<T>> work) => Scoped(sp => work(sp.GetRequiredService<AppDbContext>()));

    private Task RunJobs() => Scoped(async sp =>
    {
        await sp.GetRequiredService<NotificationJobService>().RunAsync(CancellationToken.None);
        return true;
    });

    /// <summary>"type|text with **bold**|link" of every notification, oldest first.</summary>
    private async Task<string[]> All()
    {
        var rows = await Db(c => c.Notifications.AsNoTracking().OrderBy(n => n.CreatedAt).ThenBy(n => n.Id).ToListAsync());
        return [.. rows.Select(n => n.Type + "|"
            + string.Concat(JsonSerializer.Deserialize<NotificationSpan[]>(n.TitleJson, JsonSerializerOptions.Web)!.Select(s => s.Bold ? $"**{s.Text}**" : s.Text)) + "|" + n.Link)];
    }

    private Task Send(string id, string type, string eventJson) => _factory.Services.GetRequiredService<TwitchEventSubService>().HandleMessageAsync(
        "{\"metadata\":{\"message_id\":\"" + id + "\",\"message_type\":\"notification\",\"message_timestamp\":\"2026-11-28T13:49:00Z\",\"subscription_type\":\"" + type
        + "\"},\"payload\":{\"subscription\":{\"type\":\"" + type + "\"},\"event\":" + eventJson + "}}", CancellationToken.None);

    private const string Viewer = "\"user_id\":\"9\",\"user_login\":\"viewer9\",\"user_name\":\"Viewer9\",\"broadcaster_user_id\":\"1000001\"";

    private Task<Guid> MemberId() => Db(c => c.CommunityMembers.Select(m => m.Id).SingleAsync());

    [Fact]
    public async Task Redelivered_follow_notifies_once()
    {
        for (var i = 0; i < 2; i++)
        {
            await Scoped(async sp =>
            {
                using var doc = JsonDocument.Parse("{" + Viewer + ",\"followed_at\":\"2026-11-28T13:49:00Z\"}");
                return await sp.GetRequiredService<TroubleCouple.Application.Community.CommunityEventIngest>().HandleAsync("channel.follow", doc.RootElement, "f1", CancellationToken.None);
            });
        }

        (await All()).ShouldBe([$"new_follower|**Viewer9** followed|/community?member={await MemberId()}"]);
    }

    [Fact]
    public async Task Subscriptions_resubs_and_gifts_notify()
    {
        await Send("s1", "channel.subscribe", "{" + Viewer + ",\"tier\":\"1000\",\"is_gift\":false}");
        _factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await Send("s2", "channel.subscription.message", "{" + Viewer + ",\"tier\":\"1000\",\"cumulative_months\":7}");
        _factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await Send("s3", "channel.subscription.gift", "{" + Viewer + ",\"tier\":\"1000\",\"total\":5,\"is_anonymous\":false}");
        _factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await Send("s4", "channel.subscription.gift", "{\"broadcaster_user_id\":\"1000001\",\"tier\":\"1000\",\"total\":1,\"is_anonymous\":true}");

        (await All()).ShouldBe(
        [
            "new_subscriber|**Viewer9** subscribed|/community",
            "new_subscriber|**Viewer9** resubscribed (7 months)|/community",
            "new_subscriber|**Viewer9** gifted 5 subs|/community",
            "new_subscriber|**Anonymous** gifted 1 sub|/community",
        ]);
    }

    [Fact]
    public async Task Gifted_sub_to_a_receiver_does_not_notify()
    {
        await Send("s1", "channel.subscribe", "{" + Viewer + ",\"tier\":\"1000\",\"is_gift\":true}");
        (await All()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_held_message_notifies_without_its_text()
    {
        await Send("h1", "automod.message.hold",
            """{"broadcaster_user_id":"1000001","user_id":"7","user_login":"toxic_tony99","user_name":"toxic_tony99","message_id":"msg-1","message":{"text":"you are all trash","fragments":[]},"reason":"automod","automod":{"category":"harassment","level":2,"boundaries":[]},"blocked_term":null,"held_at":"2026-11-28T13:49:00Z"}""");
        (await All()).ShouldBe(["automod_held|AutoMod held a message from **toxic_tony99**|/community"]);
    }

    private Task Clips(params string[] ids)
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/clips", HttpStatusCode.OK, "{\"data\":[" + string.Join(",", ids.Select(id =>
            "{\"id\":\"" + id + "\",\"url\":\"https://clips.twitch.tv/" + id + "\",\"creator_name\":\"pixelpanda_\",\"video_id\":\"\",\"game_id\":\"\",\"title\":\"Quota\",\"view_count\":1,\"created_at\":\"2026-11-28T10:00:00Z\",\"thumbnail_url\":\"https://clips.test/x.jpg\",\"duration\":28}")) + "],\"pagination\":{}}");
        return Scoped(sp => sp.GetRequiredService<ClipSyncService>().SyncRecentAsync(CancellationToken.None));
    }

    [Fact]
    public async Task One_new_clip_names_its_creator_and_title()
    {
        await Clips("A");
        await Clips("A");
        (await All()).ShouldBe(["new_clip|**pixelpanda_** created a clip: \"Quota\"|/clips"]);
    }

    [Fact]
    public async Task Several_new_clips_are_one_notification()
    {
        await Clips("A", "B", "C");
        (await All()).ShouldBe(["new_clip|**3 new clips** to review|/clips"]);
    }

    private Task<Guid> Session() => Db(async c =>
    {
        var category = Category.Create("511224", "Lethal Company", "", Now);
        c.Categories.Add(category);
        var user = await c.Users.Select(u => u.Id).SingleAsync();
        var s = GamingSession.Create(category.Id, "Viewer crew #13", Now.AddDays(2), "pc", 2, user, null, "everyone", null, Now);
        c.GamingSessions.Add(s);
        await c.SaveChangesAsync();
        return s.Id;
    });

    private Task<JoinResult> Join(Guid session, string? discordId) => Scoped(async sp =>
    {
        var c = sp.GetRequiredService<AppDbContext>();
        Guid? member = null;
        if (discordId is not null)
        {
            var m = await c.CommunityMembers.FirstOrDefaultAsync(x => x.DiscordUserId == discordId);
            if (m is null)
            {
                m = TroubleCouple.Domain.Community.CommunityMember.FromDiscord(discordId, "nightowl" + discordId, Now, Now);
                c.CommunityMembers.Add(m);
                await c.SaveChangesAsync();
            }

            member = m.Id;
        }

        var user = member is null ? await c.Users.Select(u => (Guid?)u.Id).SingleAsync() : null;
        return await sp.GetRequiredService<SessionService>().JoinCoreAsync(session, member, user, member is null ? ParticipantSources.Hub : ParticipantSources.Discord, CancellationToken.None);
    });

    [Fact]
    public async Task A_community_member_joining_notifies_and_a_waitlisted_one_does_not()
    {
        var id = await Session();
        await Join(id, "1");
        await Join(id, "1");
        _factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await Join(id, "2");
        await Join(id, "3");

        (await All()).ShouldBe([$"session_joined|**nightowl1** joined Viewer crew #13|/sessions?session={id}", $"session_joined|**nightowl2** joined Viewer crew #13|/sessions?session={id}"]);
    }

    [Fact]
    public async Task Hub_user_joining_own_session_does_not_notify()
    {
        await Join(await Session(), null);
        (await All()).ShouldBeEmpty();
    }

    private Task<Guid> Stream(TimeSpan startsIn) => Db(async c =>
    {
        var category = Category.Create("33", "Phasmophobia", "", Now);
        c.Categories.Add(category);
        var s = Broadcast.Create(new BroadcastDetails("Ghost night", category.Id, Now + startsIn, 120, null, [], false), BroadcastStatuses.Scheduled, await c.Users.Select(u => u.Id).SingleAsync(), Now);
        c.Streams.Add(s);
        await c.SaveChangesAsync();
        return s.Id;
    });

    [Fact]
    public async Task A_stream_notifies_30_minutes_before_once()
    {
        var id = await Stream(TimeSpan.FromMinutes(31));
        await RunJobs();
        (await All()).ShouldBeEmpty();

        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await RunJobs();
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        await RunJobs();
        (await All()).ShouldBe([$"stream_starts_soon|**Ghost night** starts in 30 minutes|/streams?stream={id}"]);
    }

    [Fact]
    public async Task Moved_stream_notifies_for_the_new_time()
    {
        var id = await Stream(TimeSpan.FromMinutes(30));
        await RunJobs();
        await Db(c => c.Database.ExecuteSqlInterpolatedAsync($"UPDATE streams SET starts_at = {Now.AddHours(3)} WHERE id = {id}"));
        await RunJobs();
        _factory.Clock.Advance(TimeSpan.FromMinutes(150));
        await RunJobs();
        (await All()).Length.ShouldBe(2);
    }

    [Fact]
    public async Task A_stream_planned_at_the_last_minute_tells_the_real_time_left()
    {
        await Stream(TimeSpan.FromMinutes(10));
        await RunJobs();
        (await All())[0].ShouldStartWith("stream_starts_soon|**Ghost night** starts in 10 minutes|");
    }

    [Fact]
    public async Task An_integration_in_error_notifies_once_a_day()
    {
        await Db(async c =>
        {
            (await c.Integrations.SingleAsync(i => i.Provider == Providers.Twitch)).MarkError("token_invalid", "Sign in again");
            return await c.SaveChangesAsync();
        });
        await RunJobs();
        await RunJobs();
        (await All()).ShouldBe(["integration_attention|**Twitch** needs attention: Sign in again|/settings/integrations"]);
        _factory.Clock.Advance(TimeSpan.FromDays(1));
        await RunJobs();
        (await All()).Length.ShouldBe(2);
    }

    private Task Failed(string type, TimeSpan ago) => Db(async c =>
    {
        var m = OutboxMessage.Create(type, null, null, "{}", Now - ago);
        m.FailPermanently("Missing Permissions", Now - ago);
        c.OutboxMessages.Add(m);
        return await c.SaveChangesAsync();
    });

    [Fact]
    public async Task A_platform_write_that_gave_up_notifies_but_an_old_one_does_not()
    {
        await Failed("discord.schedule.refresh", TimeSpan.FromMinutes(1));
        await Failed("discord.schedule.refresh", TimeSpan.FromMinutes(2));
        await Failed("twitch.schedule.upsert", TimeSpan.FromHours(2));
        await RunJobs();
        (await All()).ShouldBe(["integration_attention|**Discord** needs attention: Missing Permissions|/settings/integrations"]);
    }

    [Theory]
    [InlineData("discord.notification.dm")]
    [InlineData("discord.session.dm")]
    public async Task Failed_dm_outbox_message_does_not_raise_attention(string type)
    {
        await Failed(type, TimeSpan.FromMinutes(1));
        await RunJobs();
        (await All()).ShouldBeEmpty();
    }
}
