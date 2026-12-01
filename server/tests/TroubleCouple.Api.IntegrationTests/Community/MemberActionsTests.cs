using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Infrastructure.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Community;

/// <summary>VIP, timeout, ban and unban on Twitch now and on a linked Discord account through the outbox; manual linking (D7).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class MemberActionsTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Bans = "POST api.twitch.tv/helix/moderation/bans";
    private const string Unban = "DELETE api.twitch.tv/helix/moderation/bans";
    private const string AddVip = "POST api.twitch.tv/helix/channels/vips";
    private const string VipRole = "2000000000000000009";
    private const string DiscordUser = "555";
    private const string DiscordRoleRoute = "PUT discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/members/" + DiscordUser + "/roles/" + VipRole;
    private const string DiscordMember = "PATCH discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/members/" + DiscordUser;
    private const string DiscordBan = "PUT discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/bans/" + DiscordUser;
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    private DateTimeOffset Now => _factory.Clock.GetUtcNow();

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        await CommunitySeed.ResetAsync(_factory, discord: true);
        await Db(c =>
        {
            c.DiscordRoles.Add(new DiscordRole { RoleId = VipRole, Name = "⭐ VIP", Position = 6 });
            return c.SaveChangesAsync();
        });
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

    private Task<int> RunOutbox() => _factory.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(CancellationToken.None);

    private Task<CommunityMember> Twitch(string id = "7", string login = "pixelpanda_", bool linked = false) => Db(async c =>
    {
        var m = CommunityMember.FromTwitch(id, login, login, Now);
        if (linked)
        {
            m.LinkDiscord(CommunityMember.FromDiscord(DiscordUser, "panda_discord", Now.AddDays(-5), Now), LinkSources.Manual);
        }

        c.CommunityMembers.Add(m);
        await c.SaveChangesAsync();
        return m;
    });

    private Task<CommunityMember> DiscordOnly(string id = DiscordUser, string name = "panda_discord") => Db(async c =>
    {
        var m = CommunityMember.FromDiscord(id, name, Now.AddDays(-5), Now);
        c.CommunityMembers.Add(m);
        await c.SaveChangesAsync();
        return m;
    });

    private Task<CommunityMember> Reload(Guid id) => Db(c => c.CommunityMembers.AsNoTracking().SingleAsync(m => m.Id == id));

    private static async Task<JsonElement> Json(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).Clone();

    [Fact]
    public async Task Giving_vip_calls_twitch_and_queues_the_discord_role_when_linked()
    {
        var m = await Twitch(linked: true);
        _factory.Twitch.On(AddVip, HttpStatusCode.NoContent, "").On(DiscordRoleRoute, HttpStatusCode.NoContent, "");

        using var response = await _client.PostAsync($"/api/members/{m.Id}/vip", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await Json(response);
        body.GetProperty("discord").GetBoolean().ShouldBeTrue();
        body.GetProperty("member").GetProperty("role").GetString().ShouldBe("vip");
        _factory.Twitch.Calls.Single(c => c.Route == AddVip).Query.ShouldBe("?broadcaster_id=" + HubFactory.OwnerTwitchUserId + "&user_id=7");
        (await Reload(m.Id)).IsVip.ShouldBeTrue();
        (await Db(c => c.ModerationActions.AsNoTracking().SingleAsync())).Action.ShouldBe(ModerationActions.VipAdd);

        await RunOutbox();
        _factory.Twitch.Calls.ShouldContain(c => c.Route == DiscordRoleRoute);
    }

    [Fact]
    public async Task A_timeout_defaults_to_ten_minutes()
    {
        var m = await Twitch();
        _factory.Twitch.On(Bans, HttpStatusCode.OK, """{"data":[{}]}""");

        using var response = await _client.PostAsJsonAsync($"/api/members/{m.Id}/timeout", new { });
        using var tooLong = await _client.PostAsJsonAsync($"/api/members/{m.Id}/timeout", new { durationSec = 1_209_601 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Json(response)).GetProperty("discord").GetBoolean().ShouldBeFalse();
        _factory.Twitch.Calls.Single(c => c.Route == Bans).Body!.ShouldContain("\"duration\":600");
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var action = await Db(c => c.ModerationActions.AsNoTracking().SingleAsync());
        (action.Action, action.DurationSec, action.Result).ShouldBe((ModerationActions.Timeout, (int?)600, ModerationResults.Succeeded));
    }

    [Fact]
    public async Task A_ban_needs_a_reason()
    {
        var m = await Twitch();

        using var response = await _client.PostAsJsonAsync($"/api/members/{m.Id}/ban", new { reason = "  " });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Json(response)).GetProperty("errors").GetProperty("reason")[0].GetString().ShouldBe("Give a reason for the ban");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == Bans);
    }

    [Fact]
    public async Task A_refused_ban_is_logged_and_changes_nothing()
    {
        var m = await Twitch(linked: true);
        _factory.Twitch.On(Bans, HttpStatusCode.BadRequest, """{"status":400,"message":"The user specified in the user_id field may not be banned."}""");

        using var response = await _client.PostAsJsonAsync($"/api/members/{m.Id}/ban", new { reason = "Spam" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("Twitch refused: The user specified in the user_id field may not be banned.");
        (await Reload(m.Id)).IsBanned.ShouldBeFalse();
        var action = await Db(c => c.ModerationActions.AsNoTracking().SingleAsync());
        (action.Result, action.Error).ShouldBe((ModerationResults.Failed, "The user specified in the user_id field may not be banned."));
        (await Db(c => c.OutboxMessages.CountAsync(o => o.Type == "discord.member.action"))).ShouldBe(0);
    }

    [Fact]
    public async Task Unban_clears_the_banned_role()
    {
        var m = await Twitch(linked: true);
        _factory.Twitch.On(Bans, HttpStatusCode.OK, """{"data":[{}]}""").On(Unban, HttpStatusCode.NoContent, "").On(DiscordBan, HttpStatusCode.NoContent, "")
            .On("DELETE discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/bans/" + DiscordUser, HttpStatusCode.NoContent, "");

        using var ban = await _client.PostAsJsonAsync($"/api/members/{m.Id}/ban", new { reason = "Spam bot" });
        (await Json(ban)).GetProperty("member").GetProperty("role").GetString().ShouldBe("banned");
        using var unban = await _client.DeleteAsync($"/api/members/{m.Id}/ban");

        unban.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Reload(m.Id)).IsBanned.ShouldBeFalse();
        _factory.Twitch.Calls.Single(c => c.Route == Unban).Query.ShouldContain("user_id=7");
        await RunOutbox();
        _factory.Twitch.Calls.ShouldContain(c => c.Route == DiscordBan);
        _factory.Twitch.Calls.ShouldContain(c => c.Route == "DELETE discord.com/api/v10/guilds/" + DiscordSeed.GuildId + "/bans/" + DiscordUser);
    }

    [Fact]
    public async Task Linking_twice_is_refused_and_unlinking_restores_two_rows()
    {
        var panda = await Twitch();
        var other = await Twitch("8", "nightowl");
        var discord = await DiscordOnly();
        await Db(c =>
        {
            c.ActivityEvents.Add(ActivityEvent.Create(ActivityTypes.DiscordJoin, discord.Id, "panda_discord", null, Now.AddDays(-5), "join-555"));
            return c.SaveChangesAsync();
        });

        using var link = await _client.PostAsJsonAsync($"/api/members/{panda.Id}/link", new { discordMemberId = discord.Id });
        link.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Json(link)).GetProperty("member").GetProperty("linked").GetBoolean().ShouldBeTrue();
        (await Db(c => c.CommunityMembers.CountAsync())).ShouldBe(2);
        (await Db(c => c.ActivityEvents.AsNoTracking().SingleAsync())).MemberId.ShouldBe(panda.Id);

        // The Discord row is gone; the account now lives on panda's row.
        using var again = await _client.PostAsJsonAsync($"/api/members/{other.Id}/link", new { discordMemberId = panda.Id });
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(again)).GetProperty("title").GetString().ShouldBe("This Discord account is already linked to pixelpanda_.");

        using var unlink = await _client.DeleteAsync($"/api/members/{panda.Id}/link");
        unlink.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = await Db(c => c.CommunityMembers.AsNoTracking().ToListAsync());
        rows.Count.ShouldBe(3);
        rows.Single(r => r.DiscordUserId == DiscordUser).TwitchUserId.ShouldBeNull();

        using var notLinked = await _client.DeleteAsync($"/api/members/{panda.Id}/link");
        notLinked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(notLinked)).GetProperty("title").GetString().ShouldBe("This member is not linked.");
    }

    [Fact]
    public async Task The_link_picker_lists_discord_only_members()
    {
        await Twitch(linked: true);
        await DiscordOnly("556", "night_owl_dc");
        await DiscordOnly("557", "someone_else");

        using var response = await _client.GetAsync("/api/members/discord?q=night");

        var items = await Json(response);
        items.GetArrayLength().ShouldBe(1);
        items[0].GetProperty("name").GetString().ShouldBe("night_owl_dc");
    }

    [Fact]
    public async Task Actions_on_a_discord_only_member_go_to_discord()
    {
        var m = await DiscordOnly();
        _factory.Twitch.On(DiscordMember, HttpStatusCode.OK, "{}");

        using var response = await _client.PostAsJsonAsync($"/api/members/{m.Id}/timeout", new { durationSec = 300 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Json(response)).GetProperty("discord").GetBoolean().ShouldBeTrue();
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route.Contains("api.twitch.tv/helix/moderation"));
        await RunOutbox();
        var patch = _factory.Twitch.Calls.Single(c => c.Route == DiscordMember);
        patch.Body!.ShouldContain("\"communication_disabled_until\":\"2026-11-28T13:55:00.000Z\"");
        var logged = await Db(c => c.ModerationActions.AsNoTracking().SingleAsync());
        (logged.Platform, logged.Action, logged.Result).ShouldBe((ModerationPlatforms.Discord, ModerationActions.Timeout, ModerationResults.Succeeded));
    }

    [Fact]
    public async Task A_discord_only_ban_shows_banned_only_after_discord_confirms()
    {
        var m = await DiscordOnly();
        _factory.Twitch.On(DiscordBan, HttpStatusCode.NoContent, "");

        using var response = await _client.PostAsJsonAsync($"/api/members/{m.Id}/ban", new { reason = "Spam" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Reload(m.Id)).IsBanned.ShouldBeFalse();
        await RunOutbox();
        (await Reload(m.Id)).IsBanned.ShouldBeTrue();
    }

    [Fact]
    public async Task A_discord_only_ban_discord_refuses_changes_nothing_in_the_hub()
    {
        var m = await DiscordOnly();
        _factory.Twitch.On(DiscordBan, HttpStatusCode.Forbidden, """{"message":"Missing Permissions","code":50013}""");

        using var response = await _client.PostAsJsonAsync($"/api/members/{m.Id}/ban", new { reason = "Spam" });
        await RunOutbox();

        (await Reload(m.Id)).IsBanned.ShouldBeFalse();
        (await Db(c => c.ModerationActions.AsNoTracking().SingleAsync())).Result.ShouldBe(ModerationResults.Failed);
    }

    [Fact]
    public async Task Vip_for_a_discord_only_member_on_a_server_without_a_vip_role_is_not_claimed()
    {
        await Db(async c =>
        {
            await c.DiscordRoles.ExecuteDeleteAsync();
            return 0;
        });
        var m = await DiscordOnly();

        using var response = await _client.PostAsync($"/api/members/{m.Id}/vip", null);
        await RunOutbox();

        (await Reload(m.Id)).IsVip.ShouldBeFalse();
        var logged = await Db(c => c.ModerationActions.AsNoTracking().SingleAsync());
        (logged.Result, logged.Error).ShouldBe((ModerationResults.Failed, "This Discord server has no VIP role."));
    }

    [Fact]
    public async Task A_failing_link_leaves_both_rows_untouched()
    {
        var twitch = await Twitch();
        var discord = await DiscordOnly();
        await Db(async c =>
        {
            c.MemberNotes.Add(MemberNote.Create(discord.Id, null, "kind", Now));
            return await c.SaveChangesAsync();
        });
        // A trigger makes the last step (the Twitch row taking the Discord id) fail after the moves and the delete.
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "CREATE OR REPLACE FUNCTION fail_link() RETURNS trigger AS $$ BEGIN IF NEW.discord_user_id = '555' AND NEW.twitch_user_id IS NOT NULL THEN RAISE EXCEPTION 'boom'; END IF; RETURN NEW; END $$ LANGUAGE plpgsql;"
            + " DROP TRIGGER IF EXISTS fail_link ON community_members; CREATE TRIGGER fail_link BEFORE UPDATE ON community_members FOR EACH ROW EXECUTE FUNCTION fail_link();"));
        try
        {
            using var response = await _client.PostAsJsonAsync($"/api/members/{twitch.Id}/link", new { discordMemberId = discord.Id });
            response.IsSuccessStatusCode.ShouldBeFalse();
        }
        finally
        {
            await Db(c => c.Database.ExecuteSqlRawAsync("DROP TRIGGER IF EXISTS fail_link ON community_members; DROP FUNCTION IF EXISTS fail_link();"));
        }

        (await Db(c => c.CommunityMembers.AsNoTracking().AnyAsync(m => m.Id == discord.Id))).ShouldBeTrue();
        (await Db(c => c.MemberNotes.AsNoTracking().SingleAsync())).MemberId.ShouldBe(discord.Id);
        (await Reload(twitch.Id)).DiscordUserId.ShouldBeNull();
    }

    [Fact]
    public async Task Linking_a_merged_discord_row_names_who_has_it()
    {
        var first = await Twitch("7", "pixelpanda_");
        var second = await Twitch("8", "copycat");
        var discord = await DiscordOnly();
        (await _client.PostAsJsonAsync($"/api/members/{first.Id}/link", new { discordMemberId = discord.Id })).EnsureSuccessStatusCode();

        // Another moderator's picker still shows the old Discord row.
        using var response = await _client.PostAsJsonAsync($"/api/members/{second.Id}/link", new { discordMemberId = discord.Id, discordUserId = DiscordUser });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Json(response)).GetProperty("title").GetString().ShouldBe("This Discord account is already linked to pixelpanda_.");
    }
}
