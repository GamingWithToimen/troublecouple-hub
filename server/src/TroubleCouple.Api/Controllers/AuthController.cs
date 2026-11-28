using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Api.Auth;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Authorization;

namespace TroubleCouple.Api.Controllers;

/// <summary>Sign-in with the troublecouple Twitch account (D2c), session and logout (api.md §2).</summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(TwitchSignInService signIn, SessionService sessions, IAntiforgery antiforgery, IConfiguration configuration) : ControllerBase
{
    /// <summary>Starts the Twitch OAuth flow (PKCE, broadcaster scopes).</summary>
    [AllowAnonymous]
    [HttpGet("login/twitch")]
    public IActionResult Login([FromQuery] string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(configuration["Twitch:ClientId"]))
        {
            return Problem(statusCode: 503, title: "Twitch sign-in is not configured", detail: "Set Twitch__ClientId and Twitch__ClientSecret in .env.");
        }

        var next = Url.Action(nameof(Complete), new { returnUrl = LocalOrRoot(returnUrl) });
        return Challenge(new AuthenticationProperties { RedirectUri = next }, AuthSetup.TwitchScheme);
    }

    /// <summary>Twitch redirected back (the handler stored the result in the external cookie): decide and sign in.</summary>
    [AllowAnonymous]
    [HttpGet("complete")]
    public async Task<IActionResult> Complete([FromQuery] string? returnUrl, CancellationToken cancellationToken)
    {
        var external = await HttpContext.AuthenticateAsync(AuthSetup.ExternalScheme);
        await HttpContext.SignOutAsync(AuthSetup.ExternalScheme);
        if (!external.Succeeded || external.Principal.FindFirstValue(ClaimTypes.NameIdentifier) is not { } twitchId)
        {
            return LocalRedirect("/sign-in?error=failed");
        }

        var p = external.Principal;
        var expiresAt = external.Properties?.GetTokenValue("expires_at") is { } e
            && DateTimeOffset.TryParse(e, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : (DateTimeOffset?)null;
        var login = new TwitchLogin(
            twitchId,
            p.FindFirstValue(ClaimTypes.Name) ?? string.Empty,
            p.FindFirstValue("urn:twitch:displayname") ?? p.FindFirstValue(ClaimTypes.Name) ?? "TroubleCouple",
            p.FindFirstValue("urn:twitch:profileimageurl"),
            external.Properties?.GetTokenValue("access_token") ?? string.Empty,
            external.Properties?.GetTokenValue("refresh_token"),
            expiresAt,
            TwitchScopes.Broadcaster);

        var result = await signIn.CompleteAsync(login, cancellationToken);
        if (result.Outcome == SignInOutcome.Refused)
        {
            return LocalRedirect("/sign-in?error=not_allowed");
        }

        var session = (await sessions.GetAsync(result.UserId!.Value, cancellationToken))!;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, session.User.Id.ToString()),
            new(ClaimTypes.Name, session.User.DisplayName),
            new(AuthSetup.TeamRoleClaim, session.User.TeamRole),
        };
        claims.AddRange(RolePermissions.For(session.User.TeamRole, []).Select(permission => new Claim(AuthSetup.PermissionClaim, permission)));
        await HttpContext.SignInAsync(
            AuthSetup.SessionScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, AuthSetup.SessionScheme)),
            new AuthenticationProperties { IsPersistent = true });

        return LocalRedirect(result.Outcome == SignInOutcome.FirstSignIn ? "/sign-in?step=setup" : LocalOrRoot(returnUrl));
    }

    /// <summary>Who is signed in; also issues the antiforgery token the SPA sends back as X-XSRF-TOKEN.</summary>
    [AllowAnonymous]
    [HttpGet("session")]
    public async Task<ActionResult<SessionDto>> Session(CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Problem(statusCode: 401, title: "Sign in to continue", type: "/errors/unauthenticated");
        }

        var session = await sessions.GetAsync(User.UserId(), cancellationToken);
        if (session is null)
        {
            await HttpContext.SignOutAsync(AuthSetup.SessionScheme);
            return Problem(statusCode: 401, title: "Sign in to continue", type: "/errors/unauthenticated");
        }

        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Cookies.Append(AuthSetup.XsrfCookie, tokens.RequestToken!, new CookieOptions { HttpOnly = false, SameSite = SameSiteMode.Strict, Secure = Request.IsHttps, Path = "/" });
        return session;
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        await signIn.RecordSignOutAsync(User.UserId(), cancellationToken);
        await HttpContext.SignOutAsync(AuthSetup.SessionScheme);
        Response.Cookies.Delete(AuthSetup.XsrfCookie);
        return NoContent();
    }

    private string LocalOrRoot(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) && !url.StartsWith("/api/", StringComparison.Ordinal) ? url : "/";
}
