using System.Globalization;
using System.Threading.RateLimiting;

namespace TroubleCouple.Api.Middleware;

/// <summary>
/// Limits the sign-in flow per client IP (Phase 11, ASVS V2.2.1). It runs before authentication because the Twitch
/// callback is answered by the authentication middleware itself and never reaches a controller. The session check is
/// not part of the flow and stays unlimited. Behind Caddy the client IP comes from the forwarded headers, which are
/// only trusted from <c>Proxy:KnownNetwork</c>.
/// </summary>
public sealed class SignInRateLimitMiddleware : IDisposable
{
    private static readonly string[] SignInPaths = ["/api/auth/login/", "/api/auth/callback/", "/api/auth/complete"];

    private readonly RequestDelegate _next;
    private readonly PartitionedRateLimiter<HttpContext> _limiter;

    public SignInRateLimitMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        var perMinute = configuration.GetValue("RateLimits:SignInPerMinute", 20);
        _limiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }

    public static bool IsSignIn(PathString path) =>
        SignInPaths.Any(p => path.StartsWithSegments(p.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

    public async Task InvokeAsync(HttpContext context, IProblemDetailsService problems)
    {
        if (!IsSignIn(context.Request.Path))
        {
            await _next(context);
            return;
        }

        using var lease = await _limiter.AcquireAsync(context, 1, context.RequestAborted);
        if (lease.IsAcquired)
        {
            await _next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.Headers.RetryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait)
            ? ((int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture)
            : "60";
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = { Status = 429, Type = "/errors/rate-limited", Title = "Too many sign-in attempts. Wait a minute and try again." },
        });
    }

    public void Dispose() => _limiter.Dispose();
}
