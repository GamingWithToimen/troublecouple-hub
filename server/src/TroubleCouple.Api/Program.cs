using Microsoft.EntityFrameworkCore;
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

builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("database", tags: ["ready"])
    .AddCheck<PendingMigrationsHealthCheck>("migrations", tags: ["ready"]);

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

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

await app.RunAsync();

/// <summary>Entry point; public so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
