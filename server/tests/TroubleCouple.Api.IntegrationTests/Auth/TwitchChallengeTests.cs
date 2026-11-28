using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace TroubleCouple.Api.IntegrationTests.Auth;

/// <summary>The real Twitch handler on plain http, as in development (tests only fake the external cookie).</summary>
[Collection(DatabaseCollection.Name)]
public sealed class TwitchChallengeTests(PostgresFixture db)
{
    [Fact]
    public async Task The_correlation_cookie_survives_plain_http_and_twitch_always_asks_which_account()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(new Uri("/api/auth/login/twitch?returnUrl=/", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.Query.ShouldContain("force_verify=true");
        var correlation = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal)).ToLowerInvariant();
        // SameSite=None needs Secure, which browsers may drop on http://localhost; Lax still travels on Twitch's redirect back.
        correlation.ShouldContain("samesite=lax");
        correlation.ShouldNotContain("secure");
    }

    [Fact]
    public async Task A_failed_twitch_callback_returns_to_sign_in_instead_of_a_500()
    {
        await using var factory = new HubFactory(db.ConnectionString);
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        // No correlation cookie: exactly what happened when the cookie was dropped.
        var response = await client.GetAsync(new Uri("/api/auth/callback/twitch?code=x&state=y", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.ShouldBe("/sign-in?error=failed");
    }
}
