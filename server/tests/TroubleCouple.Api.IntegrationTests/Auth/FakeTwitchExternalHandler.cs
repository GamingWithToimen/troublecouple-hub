using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace TroubleCouple.Api.IntegrationTests.Auth;

/// <summary>
/// Stands in for "Twitch has just redirected back": it authenticates the external scheme from test headers, with the
/// claims and tokens the real Twitch handler provides, so /api/auth/complete runs exactly as in production.
/// </summary>
public sealed class FakeTwitchExternalHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder), IAuthenticationSignOutHandler
{
    public const string TwitchIdHeader = "X-Test-Twitch-Id";
    public const string TwitchLoginHeader = "X-Test-Twitch-Login";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var id = Request.Headers[TwitchIdHeader].ToString();
        if (string.IsNullOrEmpty(id))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var login = Request.Headers[TwitchLoginHeader].ToString() is { Length: > 0 } l ? l : "troublecouple";
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, id),
            new Claim(ClaimTypes.Name, login),
            new Claim("urn:twitch:displayname", "TroubleCouple"),
            new Claim("urn:twitch:profileimageurl", "https://static-cdn.jtvnw.net/jtv_user_pictures/test.png"),
        ], Scheme.Name);
        var properties = new AuthenticationProperties();
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = "real-access-token" },
            new AuthenticationToken { Name = "refresh_token", Value = "real-refresh-token" },
            new AuthenticationToken { Name = "expires_at", Value = "2026-11-28T18:00:00.0000000+00:00" },
        ]);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), properties, Scheme.Name)));
    }

    public Task SignOutAsync(AuthenticationProperties? properties) => Task.CompletedTask;
}
