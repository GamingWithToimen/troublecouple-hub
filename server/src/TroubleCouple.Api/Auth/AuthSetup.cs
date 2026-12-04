using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Authorization;

namespace TroubleCouple.Api.Auth;

/// <summary>Same-origin cookie auth with antiforgery (ADR-005) and Twitch as the only way in (ADR-004, D2c).</summary>
public static class AuthSetup
{
    public const string SessionScheme = "tc_session";
    public const string ExternalScheme = "tc_external";
    public const string TwitchScheme = "Twitch";
    public const string PermissionClaim = "permission";
    public const string TeamRoleClaim = "team_role";
    public const string XsrfCookie = "XSRF-TOKEN";

    public static IServiceCollection AddHubAuth(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        var authentication = services.AddAuthentication(SessionScheme);
        authentication
            .AddCookie(SessionScheme, o =>
            {
                o.Cookie.Name = SessionScheme;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax; // needed for the OAuth redirect back (architecture.md §6)
                o.Cookie.SecurePolicy = environment.IsDevelopment() || environment.IsEnvironment("Testing") ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                o.ExpireTimeSpan = TimeSpan.FromDays(14);
                o.SlidingExpiration = true;
                // An API answers 401/403; it never redirects to a login page.
                o.Events.OnRedirectToLogin = ctx => Problem(ctx.HttpContext, StatusCodes.Status401Unauthorized, "Sign in to continue");
                o.Events.OnRedirectToAccessDenied = ctx => Problem(ctx.HttpContext, StatusCodes.Status403Forbidden, "You don't have access to this");
                // A cookie is only as good as the user behind it: after Delete workspace the user is gone and the
                // cookie must stop working at once, not after 14 days (Phase 11, ASVS V3.3).
                o.Events.OnValidatePrincipal = async ctx =>
                {
                    var id = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                    var users = ctx.HttpContext.RequestServices.GetRequiredService<IHubUsers>();
                    if (!Guid.TryParse(id, out var userId) || await users.FindByIdAsync(userId, ctx.HttpContext.RequestAborted) is null)
                    {
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsync(SessionScheme);
                    }
                };
            })
            .AddCookie(ExternalScheme, o =>
            {
                o.Cookie.Name = ExternalScheme;
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Lax;
                o.Cookie.SecurePolicy = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                o.ExpireTimeSpan = TimeSpan.FromMinutes(10);
            });

        // Twitch is only registered once a client id is configured: an OAuth handler with an empty client id would
        // fail every request. Until then the API works and /api/auth/login/twitch explains what is missing.
        if (!string.IsNullOrWhiteSpace(configuration["Twitch:ClientId"]))
        {
            authentication.AddTwitch(TwitchScheme, o =>
            {
                o.ClientId = configuration["Twitch:ClientId"] ?? string.Empty;
                o.ClientSecret = configuration["Twitch:ClientSecret"] ?? string.Empty;
                o.CallbackPath = "/api/auth/callback/twitch";
                o.SignInScheme = ExternalScheme;
                o.UsePkce = true;
                o.SaveTokens = true;
                // The default correlation cookie is SameSite=None + Secure, which browsers may drop on http://localhost
                // ("Correlation failed"). Lax is still sent on Twitch's top-level redirect back to the callback.
                o.CorrelationCookie.SameSite = SameSiteMode.Lax;
                o.CorrelationCookie.SecurePolicy = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
                o.Events.OnRedirectToAuthorizationEndpoint = ctx =>
                {
                    // Always show Twitch's consent screen with "Not you?", so a browser signed in to another Twitch
                    // account does not silently sign in with it (D2c: only the channel account may enter).
                    ctx.Response.Redirect(ctx.RedirectUri + "&force_verify=true");
                    return Task.CompletedTask;
                };
                o.Events.OnRemoteFailure = ctx =>
                {
                    // A denied consent, an expired or missing correlation cookie: back to sign-in with a message, not a 500.
                    ctx.Response.Redirect("/sign-in?error=failed");
                    ctx.HandleResponse();
                    return Task.CompletedTask;
                };
                o.Scope.Clear();
                foreach (var scope in TwitchScopes.Broadcaster)
                {
                    o.Scope.Add(scope);
                }
            });
        }

        services.AddAntiforgery(o =>
        {
            o.HeaderName = "X-XSRF-TOKEN";
            o.Cookie.Name = "tc_af";
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.SecurePolicy = environment.IsProduction() ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        });

        services.AddAuthorizationBuilder()
            // Everything requires a signed-in user unless it explicitly allows anonymous access.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPermissionPolicies();

        return services;
    }

    private static AuthorizationBuilder AddPermissionPolicies(this AuthorizationBuilder builder)
    {
        foreach (var permission in Permissions.All)
        {
            builder.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireClaim(PermissionClaim, permission));
        }

        return builder;
    }

    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static async Task Problem(HttpContext context, int status, string title)
    {
        context.Response.StatusCode = status;
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Type = status == 401 ? "/errors/unauthenticated" : "/errors/forbidden" },
        });
    }
}
