using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Net.Http.Headers;

namespace TroubleCouple.Api;

/// <summary>
/// Serves the built SPA from the API (architecture.md §8, Phase 11). Deep links such as /settings/integrations get
/// index.html; an unknown /api, /hubs or /health path stays a 404 problem, and a missing asset stays a 404.
/// </summary>
public sealed class SpaHosting
{
    // "assets": a missing build file is a 404, not a 401 from the fallback authorization policy.
    private static readonly string[] ServerPrefixes = ["api", "hubs", "health", "assets"];

    private SpaHosting(string root)
    {
        var files = new PhysicalFileProvider(root);
        Assets = new StaticFileOptions
        {
            FileProvider = files,
            OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
                ctx.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
        };
        Index = new StaticFileOptions
        {
            FileProvider = files,
            ContentTypeProvider = new FileExtensionContentTypeProvider(),
            OnPrepareResponse = ctx => ctx.Context.Response.Headers[HeaderNames.CacheControl] = "no-cache",
        };
    }

    public StaticFileOptions Assets { get; }

    private StaticFileOptions Index { get; }

    /// <summary>The SPA when <c>Spa:Root</c> (default: wwwroot) holds an index.html; otherwise null.</summary>
    public static SpaHosting? Find(WebApplication app)
    {
        var root = app.Configuration["Spa:Root"] is { Length: > 0 } configured ? configured : Path.Combine(app.Environment.ContentRootPath, "wwwroot");
        return File.Exists(Path.Combine(root, "index.html")) ? new SpaHosting(Path.GetFullPath(root)) : null;
    }

    public void MapFallbacks(WebApplication app)
    {
        foreach (var prefix in ServerPrefixes)
        {
            // More specific than the SPA fallback, so these never return index.html.
            app.MapFallback($"/{prefix}/{{**rest}}", context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            }).AllowAnonymous();
        }

        app.MapFallbackToFile("{*path:nonfile}", "index.html", Index).AllowAnonymous();
    }
}
