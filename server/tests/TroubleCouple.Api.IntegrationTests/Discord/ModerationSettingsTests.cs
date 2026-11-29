using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Moderation tools applied to the server (D11, integrations.md §2.4).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class ModerationSettingsTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Rules = "POST discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/auto-moderation/rules";
    private const string Rule = "PATCH discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/auto-moderation/rules/rule-1";
    private const string DeleteRule = "DELETE discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/auto-moderation/rules/rule-1";
    private const string General = "PATCH discord.com/api/v10/channels/" + DiscordSeed.General;
    private const string Guild = "PATCH discord.com/api/v10/guilds/" + DiscordSeed.GuildId;
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private Task<int> Run() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private Task<HttpResponseMessage> Save(bool automod = false, bool links = false, bool slow = false, string level = "medium", bool caps = false) =>
        _client.PutAsJsonAsync(new Uri("/api/discord/moderation", UriKind.Relative), new
        {
            automodFilter = automod,
            blockUnknownLinks = links,
            capsFilter = caps,
            raidProtection = false,
            slowModeGeneral = slow,
            verificationLevel = level,
        });

    private void AcceptAll() => _factory.Twitch
        .On(Rules, HttpStatusCode.OK, """{"id":"rule-1"}""").On(Rule, HttpStatusCode.OK, """{"id":"rule-1"}""").On(DeleteRule, HttpStatusCode.NoContent, "")
        .On(General, HttpStatusCode.OK, "{}").On(Guild, HttpStatusCode.OK, "{}");

    [Fact]
    public async Task Defaults_are_off_and_read_back()
    {
        var settings = await _client.GetFromJsonAsync<JsonElement>(new Uri("/api/discord/moderation", UriKind.Relative));

        settings.GetProperty("automodFilter").GetBoolean().ShouldBeFalse();
        settings.GetProperty("verificationLevel").GetString().ShouldBe("medium");
    }

    [Fact]
    public async Task Turning_on_the_automod_filter_creates_one_rule_and_updates_it_later()
    {
        AcceptAll();

        (await Save(automod: true)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await Run();
        var created = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == Rules).Body!).RootElement;
        created.GetProperty("trigger_type").GetInt32().ShouldBe(4);
        created.GetProperty("trigger_metadata").GetProperty("presets").GetArrayLength().ShouldBe(3);
        created.GetProperty("actions")[1].GetProperty("metadata").GetProperty("channel_id").GetString().ShouldBe(DiscordSeed.ModLog);

        await Save(automod: true, level: "high");
        await Run();
        _factory.Twitch.Calls.Count(c => c.Route == Rules).ShouldBe(1);
        _factory.Twitch.Calls.Count(c => c.Route == Rule).ShouldBe(1);

        await Save(automod: false);
        await Run();
        _factory.Twitch.Calls.Count(c => c.Route == DeleteRule).ShouldBe(1);
    }

    [Fact]
    public async Task Blocking_links_exempts_mods_and_subscribers()
    {
        AcceptAll();

        await Save(links: true);
        await Run();

        var rule = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == Rules).Body!).RootElement;
        rule.GetProperty("trigger_type").GetInt32().ShouldBe(1);
        rule.GetProperty("trigger_metadata").GetProperty("regex_patterns")[0].GetString().ShouldBe("https?://");
        rule.GetProperty("exempt_roles").EnumerateArray().Select(r => r.GetString()).ShouldBe([DiscordSeed.Moderators, DiscordSeed.TwitchSubscriber], ignoreOrder: true);
    }

    [Fact]
    public async Task Slow_mode_and_verification_level_are_applied()
    {
        AcceptAll();

        await Save(slow: true, level: "high");
        await Run();

        _factory.Twitch.Calls.Single(c => c.Route == General).Body!.ShouldContain("\"rate_limit_per_user\":10");
        _factory.Twitch.Calls.Single(c => c.Route == Guild).Body!.ShouldContain("\"verification_level\":3");
    }

    [Fact]
    public async Task Caps_filter_and_raid_protection_need_no_discord_call()
    {
        AcceptAll();

        await Save(caps: true);
        await Run();

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == Rules);
    }

    [Fact]
    public async Task An_unknown_verification_level_is_refused()
    {
        var response = await Save(level: "extreme");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
