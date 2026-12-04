using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Api.IntegrationTests.Discord;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests;

/// <summary>Delete workspace (Phase 11, owner's decision 4 Dec 2026): everything goes, Twitch is revoked, TC Bot leaves.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class WorkspaceDeletionTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Revoke = "POST id.twitch.tv/oauth2/revoke";
    private const string Leave = $"DELETE discord.com/api/v10/users/@me/guilds/{DiscordSeed.GuildId}";
    private static readonly Uri Workspace = new("/api/workspace", UriKind.Relative);

    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        await DiscordSeed.ResetAsync(_factory);
        await Db(c => c.Database.ExecuteSqlRawAsync(
            "TRUNCATE stream_viewer_samples, stream_stats, outbox_messages, streams, clips, notifications, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE"));
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> work)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static HttpRequestMessage Delete(string name) =>
        new(HttpMethod.Delete, Workspace) { Content = JsonContent.Create(new { confirmName = name }) };

    private async Task<HttpClient> OwnerWithDataAsync()
    {
        var client = await _factory.CreateSignedInClientAsync();
        await DiscordSeed.ConnectAsync(_factory);
        await Db(async c =>
        {
            var user = await c.Users.Select(u => u.Id).SingleAsync();
            c.Streams.Add(Broadcast.FromTwitchBroadcast("v1", "Old stream", _factory.Clock.GetUtcNow().AddDays(-2), TimeSpan.FromHours(2), user));
            return await c.SaveChangesAsync();
        });
        Directory.CreateDirectory(_factory.MediaRoot);
        await File.WriteAllTextAsync(Path.Combine(_factory.MediaRoot, $"{Guid.NewGuid():N}.mp4"), "clip");
        _factory.Twitch.On(Revoke, HttpStatusCode.OK).On(Leave, HttpStatusCode.NoContent);
        return client;
    }

    private async Task<string> NameAsync() => await Db(c => c.Workspaces.Select(w => w.Name).SingleAsync());

    [Fact]
    public async Task A_wrong_name_is_refused_and_nothing_is_deleted()
    {
        using var client = await OwnerWithDataAsync();

        using var response = await client.SendAsync(Delete("not the name"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("Type the workspace name to confirm.");
        (await Db(c => c.Streams.CountAsync())).ShouldBe(1);
        _factory.Twitch.Calls.ShouldNotContain(c => c.Route == Revoke);
    }

    [Fact]
    public async Task Without_the_permission_it_is_forbidden()
    {
        var (client, restore) = await _factory.CreateModeratorClientAsync();
        await using (restore)
        using (client)
        {
            using var response = await client.SendAsync(Delete(await NameAsync()));
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task Everything_is_deleted_twitch_is_revoked_and_tc_bot_leaves()
    {
        using var client = await OwnerWithDataAsync();
        var name = await NameAsync();

        using var response = await client.SendAsync(Delete($"  {name} "));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("tc_session=;", StringComparison.Ordinal));
        (await Db(c => c.Streams.CountAsync())).ShouldBe(0);
        (await Db(c => c.Users.CountAsync())).ShouldBe(0);
        (await Db(c => c.Integrations.CountAsync())).ShouldBe(0);
        (await Db(c => c.AuditLog.CountAsync())).ShouldBe(0);
        Directory.EnumerateFiles(_factory.MediaRoot).ShouldBeEmpty();
        _factory.Twitch.Calls.ShouldContain(c => c.Route == Revoke);
        _factory.Twitch.Calls.ShouldContain(c => c.Route == Leave);
        // Seeded rows come back, so the next sign-in finds a working hub.
        (await NameAsync()).ShouldNotBeNullOrEmpty();
        (await Db(c => c.DiscordNotificationSettings.CountAsync())).ShouldBe(1);
        (await Db(c => c.Roles.CountAsync())).ShouldBeGreaterThan(0);
        (await client.GetAsync(Workspace)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task When_twitch_and_discord_are_down_the_data_is_still_deleted()
    {
        using var client = await OwnerWithDataAsync();
        _factory.Twitch.On(Revoke, HttpStatusCode.ServiceUnavailable).On(Leave, HttpStatusCode.ServiceUnavailable);

        using var response = await client.SendAsync(Delete(await NameAsync()));

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Db(c => c.Streams.CountAsync())).ShouldBe(0);
        (await Db(c => c.Users.CountAsync())).ShouldBe(0);
    }

    [Fact]
    public async Task The_next_sign_in_starts_the_setup()
    {
        using (var client = await OwnerWithDataAsync())
        {
            (await client.SendAsync(Delete(await NameAsync()))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var browser = _factory.CreateClient(new() { AllowAutoRedirect = false, HandleCookies = true });
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/complete");
        request.Headers.Add(Auth.FakeTwitchExternalHandler.TwitchIdHeader, HubFactory.OwnerTwitchUserId);
        using var again = await browser.SendAsync(request);

        again.Headers.Location!.ToString().ShouldBe("/sign-in?step=setup");
    }
}
