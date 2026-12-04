using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Auth;

[Collection(DatabaseCollection.Name)]
public sealed class SignInTests(PostgresFixture db) : IAsyncLifetime
{
    private HubFactory _factory = null!;

    public async Task InitializeAsync()
    {
        _factory = new HubFactory(db.ConnectionString);
        _ = _factory.Server;
        // Every test starts without users, connections or audit entries.
        await using var scope = _factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.Database.ExecuteSqlRawAsync("TRUNCATE audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE");
    }

    public Task DisposeAsync() => _factory.DisposeAsync().AsTask();

    private HttpClient Browser() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

    private static async Task<HttpResponseMessage> ReturnFromTwitch(HttpClient client, string twitchId, string returnUrl = "/")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/auth/complete?returnUrl={Uri.EscapeDataString(returnUrl)}");
        request.Headers.Add(FakeTwitchExternalHandler.TwitchIdHeader, twitchId);
        return await client.SendAsync(request);
    }

    private async Task<T> Db<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task Without_a_session_the_api_answers_401_instead_of_redirecting()
    {
        using var client = Browser();

        var response = await client.GetAsync(new Uri("/api/workspace", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_session_of_a_user_that_no_longer_exists_is_refused()
    {
        using var client = Browser();
        await ReturnFromTwitch(client, HubFactory.OwnerTwitchUserId);
        (await client.GetAsync(new Uri("/api/workspace", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.OK);

        // What Delete workspace (Phase 11) leaves behind: the browser still holds a cookie for a user that is gone.
        await Db(c => c.Database.ExecuteSqlRawAsync("TRUNCATE user_roles, user_logins, users CASCADE"));

        var response = await client.GetAsync(new Uri("/api/workspace", UriKind.Relative));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("tc_session=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_channel_account_signs_in_the_first_time_and_lands_on_the_setup_step()
    {
        using var client = Browser();

        var response = await ReturnFromTwitch(client, HubFactory.OwnerTwitchUserId);

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().ShouldBe("/sign-in?step=setup");
        response.Headers.GetValues("Set-Cookie").ShouldContain(c => c.StartsWith("tc_session=", StringComparison.Ordinal) && c.Contains("httponly", StringComparison.OrdinalIgnoreCase) && c.Contains("samesite=lax", StringComparison.OrdinalIgnoreCase));

        var session = await client.GetFromJsonAsync<SessionResponse>("/api/auth/session");
        session!.User.DisplayName.ShouldBe("TroubleCouple");
        session.User.TwitchLogin.ShouldBe("troublecouple");
        session.User.TeamRole.ShouldBe("owner");
        session.Permissions.ShouldContain("workspace.delete");
        session.Integrations.Twitch.ShouldBe("connected");
        session.Integrations.Discord.ShouldBe("disconnected");
        (await client.GetAsync(new Uri("/api/workspace", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Signing_in_stores_the_broadcaster_token_encrypted_and_seeds_preferences_and_audit()
    {
        using var client = Browser();
        await ReturnFromTwitch(client, HubFactory.OwnerTwitchUserId);

        var twitch = await Db(c => c.Integrations.AsNoTracking().SingleAsync(i => i.Provider == "twitch"));
        twitch.ExternalAccountId.ShouldBe(HubFactory.OwnerTwitchUserId);
        twitch.AccessTokenProtected.ShouldNotBeNull();
        twitch.AccessTokenProtected.ShouldNotContain("real-access-token");
        twitch.RefreshTokenProtected!.ShouldNotContain("real-refresh-token");
        twitch.Scopes.ShouldContain("channel:manage:schedule");
        twitch.TokenExpiresAt.ShouldBe(new DateTimeOffset(2026, 11, 28, 18, 0, 0, TimeSpan.Zero));

        (await Db(c => c.NotificationPreferences.CountAsync())).ShouldBe(24);
        (await Db(c => c.UserPreferences.CountAsync())).ShouldBe(1);
        var actions = await Db(c => c.AuditLog.AsNoTracking().Select(a => a.Action).ToListAsync());
        actions.ShouldContain("auth.signed_in");
        actions.ShouldContain("integration.connected");
    }

    [Fact]
    public async Task Signing_in_again_reuses_the_same_user_and_returns_to_the_requested_page()
    {
        using (var first = Browser())
        {
            await ReturnFromTwitch(first, HubFactory.OwnerTwitchUserId);
        }

        using var client = Browser();
        var response = await ReturnFromTwitch(client, HubFactory.OwnerTwitchUserId, "/streams");

        response.Headers.Location!.ToString().ShouldBe("/streams");
        (await Db(c => c.Users.CountAsync())).ShouldBe(1);
    }

    [Fact]
    public async Task Any_other_twitch_account_is_refused_and_the_refusal_is_audited()
    {
        using var client = Browser();

        var response = await ReturnFromTwitch(client, "9999999");

        response.Headers.Location!.ToString().ShouldBe("/sign-in?error=not_allowed");
        response.Headers.TryGetValues("Set-Cookie", out var cookies);
        (cookies ?? []).ShouldNotContain(c => c.StartsWith("tc_session=", StringComparison.Ordinal) && !c.StartsWith("tc_session=;", StringComparison.Ordinal));
        (await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Db(c => c.Users.CountAsync())).ShouldBe(0);
        (await Db(c => c.AuditLog.AsNoTracking().Select(a => a.Action).ToListAsync())).ShouldBe(["auth.sign_in_refused"]);
    }

    [Fact]
    public async Task An_external_return_url_is_ignored()
    {
        using var client = Browser();

        var response = await ReturnFromTwitch(client, HubFactory.OwnerTwitchUserId, "https://evil.example/steal");

        response.Headers.Location!.ToString().ShouldStartWith("/");
    }

    [Fact]
    public async Task Logout_requires_the_antiforgery_token_and_ends_the_session()
    {
        using var client = Browser();
        await ReturnFromTwitch(client, HubFactory.OwnerTwitchUserId);
        var session = await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative));
        var xsrf = session.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)).Split(';')[0]["XSRF-TOKEN=".Length..];

        (await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("X-XSRF-TOKEN", Uri.UnescapeDataString(xsrf));
        (await client.SendAsync(logout)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await client.GetAsync(new Uri("/api/auth/session", UriKind.Relative))).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Db(c => c.AuditLog.AsNoTracking().Select(a => a.Action).ToListAsync())).ShouldContain("auth.signed_out");
    }

    [Fact]
    public async Task Login_redirects_to_twitch_with_pkce_and_the_broadcaster_scopes()
    {
        using var client = Browser();

        var response = await client.GetAsync(new Uri("/api/auth/login/twitch?returnUrl=%2F", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var location = response.Headers.Location!.ToString();
        location.ShouldStartWith("https://id.twitch.tv/oauth2/authorize");
        location.ShouldContain("code_challenge_method=S256");
        location.ShouldContain("channel%3Amanage%3Aschedule");
        location.ShouldContain("redirect_uri=" + Uri.EscapeDataString("http://localhost/api/auth/callback/twitch"));
    }

    [Fact]
    public async Task Signing_in_records_the_channel_login_twitch_reports()
    {
        using var client = Browser();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/complete");
        request.Headers.Add(FakeTwitchExternalHandler.TwitchIdHeader, HubFactory.OwnerTwitchUserId);
        request.Headers.Add(FakeTwitchExternalHandler.TwitchLoginHeader, "troublecouple2418");
        using var _ = await client.SendAsync(request);

        (await Db(c => c.Workspaces.Select(w => w.TwitchChannelLogin).SingleAsync())).ShouldBe("troublecouple2418");
    }

    private sealed record SessionResponse(SessionUser User, string[] Permissions, SessionIntegrations Integrations);

    private sealed record SessionUser(Guid Id, string DisplayName, string? TwitchLogin, string? AvatarUrl, string TeamRole);

    private sealed record SessionIntegrations(string Twitch, string Discord);
}
