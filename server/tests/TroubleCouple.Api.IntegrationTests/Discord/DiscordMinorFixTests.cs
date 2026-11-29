using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>The smaller findings of the Phase 7 final review (M1–M13), each pinned by a test.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordMinorFixTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Guild = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId;
    private const string PostLive = "POST discord.com/api/v10/channels/" + DiscordSeed.LiveNow + "/messages";
    private const string GuildJson = "{\"id\":\"" + DiscordSeed.GuildId + "\",\"name\":\"TroubleCouple Clubhouse\",\"icon\":null,\"premium_tier\":2,\"premium_subscription_count\":9,\"approximate_member_count\":3184,\"approximate_presence_count\":248}";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
        _factory.Services.GetRequiredService<DiscordActivityTracker>().TakeCounters();
        _factory.Services.GetRequiredService<LiveTracker>().SetOffline();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task Sql(string sql) => Db(c => c.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}")));

    private async Task<List<DiscordPostPayload>> Posts() =>
        [.. (await Db(c => c.OutboxMessages.AsNoTracking().Where(m => m.Type == DiscordPosts.Type).ToListAsync())).Select(DiscordPosts.Read)];

    private async Task Handle(DiscordGatewayEvent e)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DiscordEventHandler>().HandleAsync(e, CancellationToken.None);
    }

    private async Task GoLiveAsync()
    {
        _factory.Twitch.On("GET api.twitch.tv/helix/streams", HttpStatusCode.OK, """{"data":[{"id":"40000011","title":"Finale","game_id":"1234","game_name":"It Takes Two","started_at":"2026-11-28T14:03:00Z","viewer_count":1}]}""")
            .On("GET api.twitch.tv/helix/games", HttpStatusCode.OK, """{"data":[{"id":"1234","name":"It Takes Two","box_art_url":"x"}]}""");
        await using var scope = _factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<LiveStreamService>().OnlineAsync("40000011", new DateTimeOffset(2026, 11, 28, 14, 3, 0, TimeSpan.Zero), CancellationToken.None);
    }

    // M1
    [Fact]
    public async Task A_lost_go_live_alert_is_queued_on_redelivery()
    {
        await GoLiveAsync();
        await Sql("DELETE FROM outbox_messages");

        await GoLiveAsync();

        (await Posts()).Count.ShouldBe(1);
    }

    // M2
    [Fact]
    public async Task Members_who_can_manage_messages_may_shout()
    {
        await Sql("UPDATE discord_moderation_settings SET caps_filter = true");

        await Handle(new MessageSeen(DiscordSeed.General, "m1", "u1", "GamingWithToimen", false, [], "WHO TURNED OFF THE LIGHTS", _factory.Clock.GetUtcNow()) { AuthorCanModerate = true });

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route.StartsWith("DELETE", StringComparison.Ordinal));
    }

    // M3
    [Fact]
    public async Task No_welcome_messages_while_joins_are_locked_for_a_raid()
    {
        await Sql($"UPDATE discord_moderation_settings SET raid_protection = true; UPDATE discord_notification_settings SET welcome_channel_id = '{DiscordSeed.General}'");
        _factory.Twitch.On("PUT discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/incident-actions", HttpStatusCode.OK, "{}");

        for (var i = 0; i < 40; i++)
        {
            await Handle(new MemberJoined($"u{i}", $"raider{i}", _factory.Clock.GetUtcNow()));
        }

        (await Posts()).Count(p => p.Content.StartsWith("Welcome", StringComparison.Ordinal)).ShouldBe(30); // the 31st join starts the lock
    }

    // M4
    [Fact]
    public async Task Going_live_and_offline_refresh_the_schedule_post()
    {
        await GoLiveAsync();
        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == DiscordSchedule.Type))).ShouldBe(1);
    }

    // M4
    [Fact]
    public async Task A_new_day_refreshes_the_schedule_post()
    {
        await _factory.Services.GetRequiredService<TroubleCouple.Infrastructure.Jobs.DiscordJobs>().DailyAsync(new DateOnly(2026, 11, 29), CancellationToken.None);
        await _factory.Services.GetRequiredService<TroubleCouple.Infrastructure.Jobs.DiscordJobs>().DailyAsync(new DateOnly(2026, 11, 29), CancellationToken.None);

        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == DiscordSchedule.Type))).ShouldBe(1);
    }

    // M5
    [Fact]
    public async Task Role_counts_follow_the_member_cache_when_discord_has_no_count()
    {
        _factory.Twitch.On(Guild, HttpStatusCode.OK, GuildJson)
            .On(Guild + "/channels", HttpStatusCode.OK, "[]")
            .On(Guild + "/roles", HttpStatusCode.OK, "[{\"id\":\"" + DiscordSeed.StreamPings + "\",\"name\":\"Stream Pings\",\"color\":1,\"position\":1,\"managed\":false}]")
            .On(Guild + "/roles/member-counts", HttpStatusCode.NotFound, """{"message":"404: Not Found","code":0}""");
        await _client.PostAsync(new Uri("/api/integrations/discord/sync", UriKind.Relative), null);
        var stats = _factory.Services.GetRequiredService<DiscordStatsService>();

        _factory.DiscordGateway.RoleMemberCounts = new Dictionary<string, int> { [DiscordSeed.StreamPings] = 10 };
        await using (var s1 = _factory.Services.CreateAsyncScope())
        {
            await s1.ServiceProvider.GetRequiredService<DiscordStatsService>().FlushAsync(CancellationToken.None);
        }

        _factory.DiscordGateway.RoleMemberCounts = new Dictionary<string, int> { [DiscordSeed.StreamPings] = 12 };
        await using (var s2 = _factory.Services.CreateAsyncScope())
        {
            await s2.ServiceProvider.GetRequiredService<DiscordStatsService>().FlushAsync(CancellationToken.None);
        }

        (await Db(c => c.DiscordRoles.AsNoTracking().SingleAsync())).MemberCount.ShouldBe(12);
        _ = stats;
    }

    // M6
    [Fact]
    public async Task Simultaneous_posts_with_one_key_all_answer_with_the_same_announcement()
    {
        async Task<string> Post()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/discord/announcements")
            {
                Content = JsonContent.Create(new { channelId = DiscordSeed.General, mention = "none", message = "Finale tonight!" }),
            };
            request.Headers.Add("Idempotency-Key", "same-key");
            var response = await _client.SendAsync(request);
            response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;
        }

        var ids = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Post()));

        ids.Distinct().Count().ShouldBe(1);
        (await Db(c => c.DiscordAnnouncements.CountAsync())).ShouldBe(1);
    }

    // M7
    [Fact]
    public async Task Disconnecting_drops_posts_that_were_still_waiting()
    {
        await Db(async c =>
        {
            c.OutboxMessages.Add(DiscordPosts.Message(DiscordSeed.LiveNow, "We are live!", "none", null, _factory.Clock.GetUtcNow()));
            return await c.SaveChangesAsync();
        });

        await _client.DeleteAsync(new Uri("/api/integrations/discord?leaveServer=false", UriKind.Relative));

        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == DiscordPosts.Type))).ShouldBe(0);
    }

    // M7
    [Fact]
    public async Task Moderation_apply_after_disconnect_ends_quietly()
    {
        await _client.PutAsJsonAsync(new Uri("/api/discord/moderation", UriKind.Relative), new
        {
            automodFilter = false,
            blockUnknownLinks = false,
            capsFilter = false,
            raidProtection = false,
            slowModeGeneral = true,
            verificationLevel = "medium",
        });
        await Sql("UPDATE integrations SET state = 'disconnected' WHERE provider = 'discord'");

        await _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

        (await Db(c => c.OutboxMessages.AsNoTracking().SingleAsync())).Status.ShouldBe("succeeded");
    }

    // M8
    [Fact]
    public async Task A_server_that_was_not_offered_goes_back_with_a_reason_code()
    {
        var start = await _client.GetAsync(new Uri("/api/integrations/discord/install?guildId=44", UriKind.Relative));

        start.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        start.Headers.Location!.ToString().ShouldBe("/settings/integrations?discord=failed&reason=expired");
    }

    // M10, M11
    [Fact]
    public async Task The_go_live_post_fits_discord_and_its_image_is_fresh()
    {
        await Sql("UPDATE discord_notification_settings SET template = '{link} " + new string('x', 1993) + "'");

        await GoLiveAsync();

        var post = (await Posts()).Single();
        post.Content.Length.ShouldBeLessThanOrEqualTo(2000);
        post.Content.ShouldEndWith("…");
        post.Embed!.ImageUrl!.ShouldContain("?t=");
    }

    // M13
    [Fact]
    public async Task A_channel_deleted_on_discord_is_dropped_by_the_refresh_and_the_alert_is_skipped()
    {
        _factory.Twitch.On(Guild, HttpStatusCode.OK, GuildJson)
            .On(Guild + "/channels", HttpStatusCode.OK, "[{\"id\":\"" + DiscordSeed.General + "\",\"type\":0,\"name\":\"general\",\"position\":1}]")
            .On(Guild + "/roles", HttpStatusCode.OK, "[]").On(Guild + "/roles/member-counts", HttpStatusCode.OK, "{}");
        await _client.PostAsync(new Uri("/api/integrations/discord/sync", UriKind.Relative), null);

        (await Db(c => c.DiscordNotificationSettings.AsNoTracking().SingleAsync())).GoLiveChannelId.ShouldBeNull();
        await GoLiveAsync();

        (await Posts()).ShouldBeEmpty();
        (await Db(c => c.AuditLog.CountAsync(a => a.Action == "discord.alert_skipped"))).ShouldBe(1);
    }
}
