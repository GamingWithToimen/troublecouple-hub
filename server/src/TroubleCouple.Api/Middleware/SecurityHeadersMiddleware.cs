namespace TroubleCouple.Api.Middleware;

/// <summary>
/// Security headers on every response, also without a reverse proxy in front (architecture.md §5, Phase 11).
/// HSTS is added separately with <c>UseHsts</c> in Production only.
/// </summary>
public sealed class SecurityHeadersMiddleware(RequestDelegate next)
{
    /// <summary>
    /// Only what the built app loads: its own scripts, styles, fonts and media (uploaded clips, D31); avatars and clip
    /// thumbnails from Twitch and Discord. <c>connect-src 'self'</c> also covers the SignalR WebSocket on the same host.
    /// Sign-in leaves through a top-level redirect, which <c>form-action</c> does not restrict.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "img-src 'self' data: https://static-cdn.jtvnw.net https://clips-media-assets2.twitch.tv https://cdn.discordapp.com; " +
        "media-src 'self'; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.ContentSecurityPolicy = ContentSecurityPolicy;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            headers["Cross-Origin-Opener-Policy"] = "same-origin";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
