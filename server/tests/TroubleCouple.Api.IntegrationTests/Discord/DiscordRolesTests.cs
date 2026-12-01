using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.Controllers;
using TroubleCouple.Application.Authorization;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>Discord roles from the hub (owner request 30 Nov 2026): create, edit and delete, called on Discord directly.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class DiscordRolesTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Guild = "discord.com/api/v10/guilds/" + DiscordSeed.GuildId;
    private const string BotUserId = "9900000000000000001";
    private const string BotRole = "2000000000000000009";
    private const string NewRole = "2000000000000000077";
    private HubFactory _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        _client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
        await Db(async c =>
        {
            // TC Bot's own role sits above Stream Pings (3) and Twitch Subscriber (4), below Moderators (5).
            c.DiscordRoles.Add(new DiscordRole { RoleId = BotRole, Name = "TC Bot", Position = 4, Managed = true });
            c.DiscordRoles.Single(r => r.RoleId == DiscordSeed.Moderators).Position = 6;
            return await c.SaveChangesAsync();
        });
        _factory.Twitch
            .On("GET discord.com/api/v10/users/@me", HttpStatusCode.OK, $$"""{"id":"{{BotUserId}}","username":"TC Bot","bot":true}""")
            .On($"GET {Guild}/members/{BotUserId}", HttpStatusCode.OK, $$"""{"user":{"id":"{{BotUserId}}"},"roles":["{{BotRole}}"]}""");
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

    private static Uri U(string path) => new(path, UriKind.Relative);

    [Fact]
    public async Task Creating_a_role_calls_discord_without_permissions_and_stores_it()
    {
        _factory.Twitch.On($"POST {Guild}/roles", HttpStatusCode.OK,
            $$"""{"id":"{{NewRole}}","name":"Lethal crew","color":16737792,"position":2,"managed":false,"hoist":true,"mentionable":false}""");

        var bad = await _client.PostAsJsonAsync(U("/api/discord/roles"), new { name = " ", color = "red", hoist = false, mentionable = false });
        bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await bad.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        errors.GetProperty("name")[0].GetString().ShouldBe("Give the role a name");
        errors.GetProperty("color")[0].GetString().ShouldBe("Pick a color like #99aab5");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == $"POST {Guild}/roles");

        var response = await _client.PostAsJsonAsync(U("/api/discord/roles"), new { name = "Lethal crew", color = "#ff6600", hoist = true, mentionable = false });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var role = await response.Content.ReadFromJsonAsync<JsonElement>();
        role.GetProperty("id").GetString().ShouldBe(NewRole);
        role.GetProperty("color").GetString().ShouldBe("#ff6600");
        role.GetProperty("hoist").GetBoolean().ShouldBeTrue();
        var sent = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == $"POST {Guild}/roles").Body!).RootElement;
        sent.GetProperty("name").GetString().ShouldBe("Lethal crew");
        sent.GetProperty("color").GetInt32().ShouldBe(0xff6600);
        sent.GetProperty("permissions").GetString().ShouldBe("0");
        sent.GetProperty("hoist").GetBoolean().ShouldBeTrue();
        var stored = await Db(c => c.DiscordRoles.AsNoTracking().SingleAsync(r => r.RoleId == NewRole));
        (stored.Name, stored.Color, stored.Hoist, stored.Mentionable).ShouldBe(("Lethal crew", 0xff6600, true, false));
        (await Db(c => c.AuditLog.AsNoTracking().CountAsync(a => a.Action == "discord.role_created" && a.EntityId == NewRole))).ShouldBe(1);
    }

    [Fact]
    public async Task Editing_and_deleting_a_role()
    {
        _factory.Twitch
            .On($"PATCH {Guild}/roles/{DiscordSeed.StreamPings}", HttpStatusCode.OK,
                $$"""{"id":"{{DiscordSeed.StreamPings}}","name":"Go-live pings","color":10070709,"position":3,"managed":false,"hoist":false,"mentionable":true}""")
            .On($"DELETE {Guild}/roles/{DiscordSeed.StreamPings}", HttpStatusCode.NoContent, "");

        var saved = await _client.PutAsJsonAsync(U($"/api/discord/roles/{DiscordSeed.StreamPings}"), new { name = "Go-live pings", color = (string?)null, hoist = false, mentionable = true });

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("name").GetString().ShouldBe("Go-live pings");
        var patch = JsonDocument.Parse(_factory.Twitch.Calls.Single(c => c.Route == $"PATCH {Guild}/roles/{DiscordSeed.StreamPings}").Body!).RootElement;
        patch.GetProperty("color").GetInt32().ShouldBe(0x99aab5); // the default
        patch.TryGetProperty("permissions", out _).ShouldBeFalse();
        (await Db(c => c.DiscordRoles.AsNoTracking().SingleAsync(r => r.RoleId == DiscordSeed.StreamPings))).Mentionable.ShouldBeTrue();

        (await _client.DeleteAsync(U($"/api/discord/roles/{DiscordSeed.StreamPings}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Db(c => c.DiscordRoles.AsNoTracking().AnyAsync(r => r.RoleId == DiscordSeed.StreamPings))).ShouldBeFalse();
        (await Db(c => c.AuditLog.AsNoTracking().Select(a => a.Action).Where(a => a.StartsWith("discord.role_")).ToListAsync()))
            .ShouldBe(["discord.role_saved", "discord.role_deleted"], ignoreOrder: true);
    }

    [Fact]
    public async Task Managed_and_higher_roles_are_refused()
    {
        async Task<string?> Refusal(HttpResponseMessage r)
        {
            r.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString();
        }

        var body = new { name = "x", color = "#99aab5", hoist = false, mentionable = false };
        (await Refusal(await _client.PutAsJsonAsync(U($"/api/discord/roles/{DiscordSeed.TwitchSubscriber}"), body))).ShouldBe("Discord manages this role.");
        (await Refusal(await _client.DeleteAsync(U($"/api/discord/roles/{DiscordSeed.GuildId}")))).ShouldBe("Discord manages this role."); // @everyone
        (await Refusal(await _client.DeleteAsync(U($"/api/discord/roles/{DiscordSeed.Moderators}"))))
            .ShouldBe("TC Bot can only change roles below its own. Move TC Bot's role up in Discord.");
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route.StartsWith($"DELETE {Guild}/roles", StringComparison.Ordinal) || c.Route.StartsWith($"PATCH {Guild}/roles", StringComparison.Ordinal));

        _factory.Twitch.On($"PATCH {Guild}/roles/{DiscordSeed.StreamPings}", HttpStatusCode.BadRequest, """{"message":"Invalid Form Body","code":50035}""");
        (await Refusal(await _client.PutAsJsonAsync(U($"/api/discord/roles/{DiscordSeed.StreamPings}"), body))).ShouldBe("Discord refused: Invalid Form Body");
    }

    [Fact]
    public async Task Moderators_without_discord_write_cannot_change_roles()
    {
        // Review M11: a real moderator request (no areas), through the whole policy pipeline.
        var (moderator, restore) = await _factory.CreateModeratorClientAsync();
        await using (restore)
        using (moderator)
        {
            var body = new { name = "x", color = "#99aab5", hoist = false, mentionable = false };
            (await moderator.PostAsJsonAsync(U("/api/discord/roles"), body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await moderator.PutAsJsonAsync(U($"/api/discord/roles/{DiscordSeed.StreamPings}"), body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await moderator.DeleteAsync(U($"/api/discord/roles/{DiscordSeed.StreamPings}"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        _factory.Twitch.Calls.ShouldNotContain(c => c.Route.Contains("/roles", StringComparison.Ordinal) && !c.Route.StartsWith("GET", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_a_role_forgets_it_and_a_role_already_gone_from_discord_is_removed()
    {
        // Review M8: the go-live mention pointed at Stream Pings; a role deleted on Discord first answers 404 Unknown Role.
        _factory.Twitch.On($"DELETE {Guild}/roles/{DiscordSeed.StreamPings}", HttpStatusCode.NotFound, """{"message":"Unknown Role","code":10011}""");

        (await _client.DeleteAsync(U($"/api/discord/roles/{DiscordSeed.StreamPings}"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await Db(c => c.DiscordRoles.AsNoTracking().AnyAsync(r => r.RoleId == DiscordSeed.StreamPings))).ShouldBeFalse();
        (await Db(c => c.DiscordNotificationSettings.AsNoTracking().SingleAsync())).Mention.ShouldBe("none");
    }

    [Fact]
    public async Task A_refused_create_says_what_discord_said()
    {
        // Review M9: a 403 on create is not about role order.
        _factory.Twitch.On($"POST {Guild}/roles", HttpStatusCode.Forbidden, """{"message":"Missing Permissions","code":50013}""");

        var response = await _client.PostAsJsonAsync(U("/api/discord/roles"), new { name = "Lethal crew", color = "#ff6600", hoist = false, mentionable = false });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString()
            .ShouldBe("TC Bot needs the Manage Roles permission on the Discord server.");
    }
}
