using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Connect Discord: identify + guilds, choose a server, install TC Bot (integrations.md §2.1).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordConnectTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Token = "POST discord.com/api/v10/oauth2/token";
    private const string UserGuilds = "GET discord.com/api/v10/users/@me/guilds";
    private const string Guild = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId;
    private const string Channels = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/channels";
    private const string Roles = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/roles";
    private const string RoleCounts = "GET discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/roles/member-counts";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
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

    private static string Query(Uri location, string key) =>
        System.Web.HttpUtility.ParseQueryString(location.Query)[key] ?? string.Empty;

    private async Task<string> StartAsync()
    {
        var start = await _client.GetAsync(new Uri("/api/integrations/discord/connect", UriKind.Relative));
        start.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        return Query(start.Headers.Location!, "state");
    }

    private async Task ChooseStepAsync()
    {
        var state = await StartAsync();
        _factory.Twitch.On(Token, HttpStatusCode.OK, """{"access_token":"user-token","token_type":"Bearer"}""")
            .On(UserGuilds, HttpStatusCode.OK, "[" +
                "{\"id\":\"" + DiscordSeed.GuildId + "\",\"name\":\"TroubleCouple Clubhouse\",\"icon\":null,\"owner\":true,\"permissions\":\"0\"}," +
                "{\"id\":\"43\",\"name\":\"Squad Goals NL\",\"icon\":null,\"owner\":false,\"permissions\":\"32\"}," +
                "{\"id\":\"44\",\"name\":\"Just a member\",\"icon\":null,\"owner\":false,\"permissions\":\"1024\"}]");
        var back = await _client.GetAsync(new Uri($"/api/integrations/discord/callback?code=abc&state={state}", UriKind.Relative));
        back.Headers.Location!.ToString().ShouldBe("/settings/integrations?discord=choose");
    }

    [Fact]
    public async Task Connect_redirects_to_discord_with_identify_and_guilds()
    {
        var start = await _client.GetAsync(new Uri("/api/integrations/discord/connect", UriKind.Relative));

        start.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var to = start.Headers.Location!;
        to.GetLeftPart(UriPartial.Path).ShouldBe("https://discord.com/oauth2/authorize");
        Query(to, "client_id").ShouldBe("1111");
        Query(to, "scope").ShouldBe("identify guilds");
        Query(to, "response_type").ShouldBe("code");
        Query(to, "redirect_uri").ShouldBe("http://localhost/api/integrations/discord/callback");
        Query(to, "state").Length.ShouldBeGreaterThan(20);
    }

    [Fact]
    public async Task Only_servers_with_manage_server_are_offered()
    {
        await ChooseStepAsync();

        var guilds = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/integrations/discord/guilds", UriKind.Relative));

        guilds.GetArrayLength().ShouldBe(2);
        guilds[0].GetProperty("name").GetString().ShouldBe("TroubleCouple Clubhouse");
        guilds[0].GetProperty("role").GetString().ShouldBe("Owner");
        guilds[1].GetProperty("role").GetString().ShouldBe("Admin");
    }

    [Fact]
    public async Task Installing_the_bot_connects_the_server_and_applies_the_default_channels()
    {
        await ChooseStepAsync();
        await _client.GetAsync(new Uri("/api/integrations/discord/guilds", UriKind.Relative));

        var install = await _client.GetAsync(new Uri($"/api/integrations/discord/install?guildId={DiscordSeed.GuildId}", UriKind.Relative));
        install.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var to = install.Headers.Location!;
        Query(to, "permissions").ShouldBe("1108370254900");
        Query(to, "scope").ShouldBe("bot applications.commands");
        Query(to, "guild_id").ShouldBe(DiscordSeed.GuildId);
        Query(to, "disable_guild_select").ShouldBe("true");

        _factory.Twitch.On(Token, HttpStatusCode.OK, "{\"access_token\":\"user-token-2\",\"guild\":{\"id\":\"" + DiscordSeed.GuildId + "\"}}")
            .On(Guild, HttpStatusCode.OK, "{\"id\":\"" + DiscordSeed.GuildId + "\",\"name\":\"TroubleCouple Clubhouse\",\"icon\":null,\"premium_tier\":2,\"premium_subscription_count\":9,\"approximate_member_count\":3184,\"approximate_presence_count\":248}")
            .On(Channels, HttpStatusCode.OK, "[" +
                "{\"id\":\"" + DiscordSeed.LiveNow + "\",\"type\":0,\"name\":\"live-now\",\"position\":1}," +
                "{\"id\":\"" + DiscordSeed.ModLog + "\",\"type\":0,\"name\":\"mod-log\",\"position\":2}," +
                "{\"id\":\"" + DiscordSeed.General + "\",\"type\":0,\"name\":\"general\",\"position\":3}," +
                "{\"id\":\"" + DiscordSeed.Lobby + "\",\"type\":2,\"name\":\"Lobby\",\"position\":4}," +
                "{\"id\":\"99\",\"type\":11,\"name\":\"a thread\",\"position\":5}]")
            .On(Roles, HttpStatusCode.OK, "[" +
                "{\"id\":\"" + DiscordSeed.StreamPings + "\",\"name\":\"Stream Pings\",\"color\":16498468,\"position\":3,\"managed\":false}," +
                "{\"id\":\"" + DiscordSeed.TwitchSubscriber + "\",\"name\":\"Twitch Subscriber\",\"color\":12616956,\"position\":4,\"managed\":true}]")
            .On(RoleCounts, HttpStatusCode.OK, "{\"" + DiscordSeed.StreamPings + "\":1204,\"" + DiscordSeed.TwitchSubscriber + "\":146}");

        var back = await _client.GetAsync(new Uri($"/api/integrations/discord/callback?code=def&state={Query(to, "state")}&guild_id={DiscordSeed.GuildId}&permissions=1108370254900", UriKind.Relative));

        back.Headers.Location!.ToString().ShouldBe("/settings/integrations?discord=connected");
        var discord = await Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == Providers.Discord));
        discord.State.ShouldBe(IntegrationStates.Connected);
        discord.ExternalAccountId.ShouldBe(DiscordSeed.GuildId);
        discord.ExternalAccountName.ShouldBe("TroubleCouple Clubhouse");
        var settings = await Db(c => c.DiscordNotificationSettings.AsNoTracking().SingleAsync());
        settings.GoLiveChannelId.ShouldBe(DiscordSeed.LiveNow);
        settings.LogChannelId.ShouldBe(DiscordSeed.ModLog);
        settings.ScheduleChannelId.ShouldBeNull(); // no #stream-schedule on this server
        settings.Mention.ShouldBe("role:" + DiscordSeed.StreamPings);
        (await Db(c => c.DiscordChannels.CountAsync())).ShouldBe(4); // the thread is left out
        var sub = await Db(c => c.DiscordRoles.AsNoTracking().SingleAsync(r => r.RoleId == DiscordSeed.TwitchSubscriber));
        sub.SyncedWithTwitch.ShouldBeTrue();
        sub.MemberCount.ShouldBe(146);
        (await Db(c => c.AuditLog.CountAsync(a => a.Action == "integration.connected" && a.EntityId == "discord"))).ShouldBe(1);

        var list = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/integrations", UriKind.Relative));
        var card = list.EnumerateArray().Single(i => i.GetProperty("provider").GetString() == "discord");
        card.GetProperty("permissionCount").GetInt32().ShouldBe(13);
    }

    [Fact]
    public async Task Default_channels_are_found_behind_emoji_and_separators()
    {
        await DiscordSeed.ConnectAsync(_factory);
        await Db(c => c.Database.ExecuteSqlRawAsync(
            $"UPDATE discord_channels SET name = '🔴・live-now' WHERE channel_id = '{DiscordSeed.LiveNow}'; UPDATE discord_channels SET name = '🎬・stream-clips' WHERE channel_id = '{DiscordSeed.StreamClips}'; UPDATE discord_notification_settings SET go_live_channel_id = NULL, clip_channel_id = NULL"));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TroubleCouple.Application.Discord.DiscordRefreshService>().ApplyDefaultsAsync(CancellationToken.None);
        }

        var settings = await Db(c => c.DiscordNotificationSettings.AsNoTracking().SingleAsync());
        settings.GoLiveChannelId.ShouldBe(DiscordSeed.LiveNow);
        settings.ClipChannelId.ShouldBe(DiscordSeed.StreamClips);
    }

    [Fact]
    public async Task Sync_fills_only_empty_channels_and_keeps_choices()
    {
        await DiscordSeed.ConnectAsync(_factory);
        // The team chose #general for go-live; the clip channel was not visible before.
        await Db(c => c.Database.ExecuteSqlRawAsync($"UPDATE discord_notification_settings SET go_live_channel_id = '{DiscordSeed.General}', clip_channel_id = NULL, mention = 'none'"));

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TroubleCouple.Application.Discord.DiscordRefreshService>().ApplyDefaultsAsync(CancellationToken.None, fillOnly: true);
        }

        var settings = await Db(c => c.DiscordNotificationSettings.AsNoTracking().SingleAsync());
        settings.GoLiveChannelId.ShouldBe(DiscordSeed.General);
        settings.ClipChannelId.ShouldBe(DiscordSeed.StreamClips);
        settings.Mention.ShouldBe("none");
    }

    [Fact]
    public async Task A_server_that_was_not_offered_cannot_be_installed()
    {
        await ChooseStepAsync();

        var install = await _client.GetAsync(new Uri("/api/integrations/discord/install?guildId=44", UriKind.Relative));

        install.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_wrong_state_is_refused()
    {
        await StartAsync();

        var back = await _client.GetAsync(new Uri("/api/integrations/discord/callback?code=abc&state=forged", UriKind.Relative));

        back.Headers.Location!.ToString().ShouldStartWith("/settings/integrations?discord=failed&reason=");
        Uri.UnescapeDataString(back.Headers.Location!.ToString()).ShouldContain("The sign-in with Discord expired. Try again.");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == Token);
    }

    [Fact]
    public async Task Declining_on_discord_says_so()
    {
        var state = await StartAsync();

        var back = await _client.GetAsync(new Uri($"/api/integrations/discord/callback?error=access_denied&state={state}", UriKind.Relative));

        Uri.UnescapeDataString(back.Headers.Location!.ToString()).ShouldContain("Discord was not authorized, so nothing changed.");
    }

    [Fact]
    public async Task Disconnect_can_remove_the_bot_from_the_server()
    {
        await DiscordSeed.ConnectAsync(_factory);

        (await _client.DeleteAsync(new Uri("/api/integrations/discord?leaveServer=false", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == "discord.leave"))).ShouldBe(0);
        (await Db(c => c.Integrations.SingleAsync(i => i.Provider == Providers.Discord))).State.ShouldBe(IntegrationStates.Disconnected);

        await DiscordSeed.ResetAsync(_factory);
        _client.Dispose();
        _client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
        (await _client.DeleteAsync(new Uri("/api/integrations/discord?leaveServer=true", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Db(c => c.OutboxMessages.CountAsync(m => m.Type == "discord.leave"))).ShouldBe(1);
    }

    [Fact]
    public async Task Without_app_keys_connect_explains_the_setup()
    {
        await using var bare = new HubFactory(db.ConnectionString, new Dictionary<string, string> { ["Discord:BotToken"] = "" });
        using var client = await bare.CreateSignedInClientAsync();

        var start = await client.GetAsync(new Uri("/api/integrations/discord/connect", UriKind.Relative));

        start.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        Uri.UnescapeDataString(start.Headers.Location!.ToString()).ShouldContain("Discord is not set up on the server yet. Add the Discord app keys to .env.");
    }
}
