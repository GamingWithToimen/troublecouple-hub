using Microsoft.EntityFrameworkCore;
using TroubleCouple.Api;
using TroubleCouple.Api.Auth;
using TroubleCouple.Api.Hubs;
using TroubleCouple.Api.Middleware;
using TroubleCouple.Application;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Infrastructure;
using TroubleCouple.Infrastructure.Persistence;
using TroubleCouple.Integrations.Discord;
using TroubleCouple.Integrations.Twitch;

var builder = WebApplication.CreateBuilder(args);

// Structured logging with the built-in JSON console formatter (no extra dependency): one JSON object per line,
// scopes included so every entry carries the request correlation id. Development keeps the readable console.
if (!builder.Environment.IsDevelopment())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o =>
    {
        o.IncludeScopes = true;
        o.UseUtcTimestamp = true;
        o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
    });
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddTwitchIntegration(builder.Configuration);
builder.Services.AddDiscordIntegration(builder.Configuration);
builder.Services.AddSignalR();
builder.Services.AddSingleton<ILiveNotifier, SignalRLiveNotifier>();
builder.Services.AddHubAuth(builder.Configuration, builder.Environment);
// Unsafe requests to controllers need the antiforgery header (ADR-005).
builder.Services.AddControllers(o => o.Filters.Add<ValidateAntiforgeryFilter>());
builder.Services.AddOpenApi();

// Every error response is RFC 7807 ProblemDetails with a trace id (api.md §1).
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["traceId"] = System.Diagnostics.Activity.Current?.Id ?? ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Posting to Discord is rate limited per user: 10 a minute (api.md §1). A 429 carries Retry-After.
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(TroubleCouple.Api.Controllers.DiscordController.DiscordPostLimit, context =>
        System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            context.User.Identity?.Name ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        var http = context.HttpContext;
        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        http.Response.Headers.RetryAfter = context.Lease.TryGetMetadata(System.Threading.RateLimiting.MetadataName.RetryAfter, out var wait)
            ? ((int)Math.Ceiling(wait.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "60";
        await http.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = 429, Type = "/errors/rate-limited", Title = "That is a lot of posts. Wait a minute and try again." },
        });
    };
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"])
    .AddCheck<PendingMigrationsHealthCheck>("migrations", tags: ["ready"]);

// Behind Caddy (docker-compose.prod.yml) the client IP and scheme come from X-Forwarded-*, trusted only from the proxy's
// network. Empty trust lists would mean "trust everyone" in ASP.NET Core, so without Proxy:KnownNetwork the forwarded
// headers are not read at all and a visitor cannot spoof an address (Phase 11).
var proxyNetwork = builder.Configuration["Proxy:KnownNetwork"];
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    if (!string.IsNullOrWhiteSpace(proxyNetwork))
    {
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(proxyNetwork));
    }
});

var app = builder.Build();

if (!string.IsNullOrWhiteSpace(proxyNetwork))
{
    app.UseForwardedHeaders();
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
if (app.Environment.IsProduction())
{
    app.UseHsts();
}
app.UseExceptionHandler();
app.UseStatusCodePages();

// Production (Phase 11): the image carries the built SPA in wwwroot (or Spa:Root). Hashed assets are cached for a
// year; index.html is never cached so a new release shows at once. Development uses the Vite dev server instead.
var spa = SpaHosting.Find(app);
if (spa is not null)
{
    app.UseStaticFiles(spa.Assets);
}

// Routing after the static files: the static file middleware skips requests that already have an endpoint, and the
// SPA's fallbacks would otherwise claim every built file.
app.UseRouting();

app.UseMiddleware<SignInRateLimitMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Development (and tests) apply migrations on start; production uses the one-off migrate bundle (database.md §1).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}

// Liveness only says the process is up; it runs no checks and reveals nothing (api.md §14).
app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
// Readiness: database reachable and migrations applied. Internal network only in production.
app.MapHealthChecks("/health/ready", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();
app.MapControllers();
app.MapHub<LiveHub>("/hubs/live");
if (spa is not null)
{
    spa.MapFallbacks(app);
}

await app.RunAsync();

/// <summary>Entry point; public so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
