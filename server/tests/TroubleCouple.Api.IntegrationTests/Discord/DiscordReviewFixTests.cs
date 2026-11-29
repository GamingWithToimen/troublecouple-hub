using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Infrastructure.Jobs;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Findings of the Phase 7 final review, each pinned by a test.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordReviewFixTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Guild = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId;
    private const string PostLive = "POST discord.com/api/v10/channels/" + DiscordSeed.LiveNow + "/messages";
    private const string Rules = "POST discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/auto-moderation/rules";
    private const string PatchGuild = "PATCH discord.com/api/v10/guilds/" + DiscordSeed.GuildId;
    private const string PatchGeneral = "PATCH discord.com/api/v10/channels/" + DiscordSeed.General;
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

    private Task Sql(string sql) => Db(c => c.Database.ExecuteSqlRawAsync(sql));

    private Task<int> Run() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private Task<Integration> Discord() => Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Discord));

    private Task<List<OutboxMessage>> Posts() => Db(c => c.OutboxMessages.AsNoTracking().Where(m => m.Type == DiscordPosts.Type).ToListAsync());

    private Task<Guid> AddClip(int views, string status) => Db(async c =>
    {
        var clip = Clip.FromTwitch(ClipKinds.Clip, "Slug" + Guid.NewGuid().ToString("N")[..6], "Old favourite", null, null, "pixelpanda_", _factory.Clock.GetUtcNow().AddDays(-90), 28, views,
            "https://clips.test/t.jpg", "https://clips.twitch.tv/x", null, null, _factory.Clock.GetUtcNow());
        if (status != ClipStatuses.Processing)
        {
            clip.SetStatus(status);
        }

        c.Clips.Add(clip);
        await c.SaveChangesAsync();
        return clip.Id;
    });

    private async Task Milestone(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var dbc = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var clip = await dbc.Clips.SingleAsync(c => c.Id == id);
        await scope.ServiceProvider.GetRequiredService<DiscordNotificationService>().QueueMilestoneAsync(clip, CancellationToken.None);
        await dbc.SaveChangesAsync();
    }

    // C1
    [Fact]
    public async Task Only_published_clips_are_announced_for_1000_views()
    {
        var hidden = await AddClip(5000, ClipStatuses.Archived);
        var shown = await AddClip(5000, ClipStatuses.Published);

        await Milestone(hidden);
        await Milestone(shown);

        (await Posts()).Count.ShouldBe(1);
        (await Db(c => c.Clips.AsNoTracking().SingleAsync(x => x.Id == hidden))).ViewsMilestoneNotifiedAt.ShouldNotBeNull();
    }

    // C1
    [Fact]
    public async Task Milestones_reached_while_discord_is_disconnected_are_not_announced_later()
    {
        var id = await AddClip(5000, ClipStatuses.Published);
        await Sql("UPDATE integrations SET state = 'disconnected' WHERE provider = 'discord'");
        await Milestone(id);

        await Sql("UPDATE integrations SET state = 'connected' WHERE provider = 'discord'");
        await Milestone(id);

        (await Posts()).ShouldBeEmpty();
    }

    // I1
    [Fact]
    public async Task A_channel_the_bot_cannot_see_does_not_disconnect_the_server()
    {
        await DiscordConnection_Post();
        _factory.Twitch.On(PostLive, HttpStatusCode.Forbidden, """{"message":"Missing Access","code":50001}""").On(Guild, HttpStatusCode.OK, GuildJson);

        await Run();

        (await Discord()).State.ShouldBe(IntegrationStates.Connected);
        (await Posts()).Single().LastError.ShouldBe("TC Bot cannot see this channel. Give TC Bot access to it in Discord, or pick another channel.");
    }

    private Task DiscordConnection_Post() => Db(async c =>
    {
        c.OutboxMessages.Add(DiscordPosts.Message(DiscordSeed.LiveNow, "We are live!", "none", null, _factory.Clock.GetUtcNow()));
        return await c.SaveChangesAsync();
    });

    // I1
    [Fact]
    public async Task A_successful_sync_clears_the_error()
    {
        await Sql("UPDATE integrations SET state = 'error', last_error_message = 'x' WHERE provider = 'discord'");
        _factory.Twitch.On(Guild, HttpStatusCode.OK, GuildJson)
            .On(Guild + "/channels", HttpStatusCode.OK, "[]").On(Guild + "/roles", HttpStatusCode.OK, "[]").On(Guild + "/roles/member-counts", HttpStatusCode.OK, "{}");

        (await _client.PostAsync(new Uri("/api/integrations/discord/sync", UriKind.Relative), null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await Discord()).State.ShouldBe(IntegrationStates.Connected);
    }

    // I3
    [Fact]
    public async Task The_periodic_refresh_notices_a_kicked_bot()
    {
        _factory.Twitch.On(Guild, HttpStatusCode.Forbidden, """{"message":"Missing Access","code":50001}""");

        await _factory.Services.GetRequiredService<DiscordJobs>().RefreshNowAsync(CancellationToken.None);

        var discord = await Discord();
        discord.State.ShouldBe(IntegrationStates.Error);
        discord.LastErrorMessage.ShouldBe("TC Bot lost access to the server. Reconnect Discord in Settings.");
    }

    // I2
    [Fact]
    public async Task Reconnecting_keeps_the_chosen_channels_and_mention()
    {
        await Sql($"UPDATE discord_notification_settings SET go_live_channel_id = '{DiscordSeed.General}', mention = 'none'");
        _factory.Twitch.On(Guild, HttpStatusCode.OK, GuildJson)
            .On(Guild + "/channels", HttpStatusCode.OK, "[{\"id\":\"" + DiscordSeed.LiveNow + "\",\"type\":0,\"name\":\"live-now\",\"position\":1},{\"id\":\"" + DiscordSeed.General + "\",\"type\":0,\"name\":\"general\",\"position\":2}]")
            .On(Guild + "/roles", HttpStatusCode.OK, "[{\"id\":\"" + DiscordSeed.StreamPings + "\",\"name\":\"Stream Pings\",\"color\":1,\"position\":1,\"managed\":false}]")
            .On(Guild + "/roles/member-counts", HttpStatusCode.OK, "{}");

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var userId = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Select(u => u.Id).FirstAsync();
            await scope.ServiceProvider.GetRequiredService<DiscordConnectService>().CompleteInstallAsync(DiscordSeed.GuildId, userId, CancellationToken.None);
        }

        var settings = await Db(c => c.DiscordNotificationSettings.AsNoTracking().SingleAsync());
        settings.GoLiveChannelId.ShouldBe(DiscordSeed.General);
    }

    // I4
    [Fact]
    public async Task Events_from_another_server_are_ignored()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DiscordEventHandler>();

        await handler.HandleAsync(new MessageSeen(DiscordSeed.General, "m", "u", "stranger", false, [], "hello from elsewhere", _factory.Clock.GetUtcNow()) { GuildId = "999" }, CancellationToken.None);
        await handler.HandleAsync(new MessageSeen(DiscordSeed.General, "m2", "u", "NachtUil", false, [], "hello", _factory.Clock.GetUtcNow()) { GuildId = DiscordSeed.GuildId }, CancellationToken.None);

        _factory.Services.GetRequiredService<DiscordActivityTracker>().Recent.Select(m => m.Author).ShouldBe(["NachtUil"]);
    }

    // I5
    [Fact]
    public async Task A_bot_side_tool_does_not_touch_the_servers_own_settings()
    {
        (await _client.PutAsJsonAsync(new Uri("/api/discord/moderation", UriKind.Relative), new
        {
            automodFilter = false,
            blockUnknownLinks = false,
            capsFilter = true,
            raidProtection = false,
            slowModeGeneral = false,
            verificationLevel = "medium",
        })).StatusCode.ShouldBe(HttpStatusCode.OK);

        await Run();

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == PatchGuild);
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == PatchGeneral);
    }

    // I5
    [Fact]
    public async Task A_created_rule_is_remembered_even_when_a_later_step_fails()
    {
        _factory.Twitch.On(Rules, HttpStatusCode.OK, """{"id":"rule-1"}""").On(PatchGuild, HttpStatusCode.Forbidden, """{"message":"Missing Permissions","code":50013}""");

        await _client.PutAsJsonAsync(new Uri("/api/discord/moderation", UriKind.Relative), new
        {
            automodFilter = true,
            blockUnknownLinks = false,
            capsFilter = false,
            raidProtection = false,
            slowModeGeneral = false,
            verificationLevel = "high",
        });
        await Run();

        (await Db(c => c.DiscordModerationSettings.AsNoTracking().SingleAsync())).AutomodRuleIds["filter"].ShouldBe("rule-1");
    }

    // I6
    [Fact]
    public async Task Posts_carry_a_nonce_so_a_retry_after_a_timeout_is_not_posted_twice()
    {
        await DiscordConnection_Post();
        _factory.Twitch.On(PostLive, HttpStatusCode.OK, """{"id":"1"}""");

        await Run();

        var body = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == PostLive).Body!).RootElement;
        body.GetProperty("enforce_nonce").GetBoolean().ShouldBeTrue();
        body.GetProperty("nonce").GetString()!.Length.ShouldBeLessThanOrEqualTo(25);
    }

    // I7
    [Fact]
    public async Task Every_channel_can_be_chosen()
    {
        var response = await _client.PutAsJsonAsync(new Uri("/api/discord/notifications", UriKind.Relative), new
        {
            onGoLive = true,
            onScheduleChange = true,
            onClipViews = true,
            onRaid = false,
            goLiveChannelId = DiscordSeed.LiveNow,
            mention = "none",
            template = "Live: {title}",
            welcomeTemplate = "Welcome {member}",
            scheduleChannelId = DiscordSeed.General,
            clipChannelId = DiscordSeed.General,
            welcomeChannelId = DiscordSeed.General,
            logChannelId = DiscordSeed.General,
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("clipChannelId").GetString().ShouldBe(DiscordSeed.General);
        json.GetProperty("welcomeChannelId").GetString().ShouldBe(DiscordSeed.General);
        json.GetProperty("logChannelId").GetString().ShouldBe(DiscordSeed.General);
        json.GetProperty("scheduleChannelId").GetString().ShouldBe(DiscordSeed.General);
    }
}
