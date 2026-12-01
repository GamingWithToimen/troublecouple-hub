using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>
/// TC Bot's lifecycle and chores (integrations.md §2.3): the gateway runs while Discord is connected and the app keys
/// are set; counters are flushed every minute and the server is refreshed every 5 minutes ("Online now").
/// </summary>
public sealed partial class DiscordJobs(
    IServiceScopeFactory scopes, IDiscordGateway gateway, IConfiguration configuration, TimeProvider clock, ILogger<DiscordJobs> logger) : BackgroundService, IDiscordBotControl
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>
    /// Counter flushes and history recounts write the same daily rows: they take turns (review M10), so a long startup
    /// recount and the minute flush or 5-minute recount never overwrite each other's counts.
    /// </summary>
    private readonly SemaphoreSlim _counts = new(1, 1);
    private bool _running;
    private bool _subscribed;
    private bool _toldNotConfigured;
    private CancellationToken _stopping = CancellationToken.None;
    private Task _startup = Task.CompletedTask;

    /// <summary>The refresh and 14-day history recount after the bot (re)started; runs after the start returns.</summary>
    public Task StartupWork => _startup;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _stopping = stoppingToken;
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        await SafelyAsync("bot", EnsureBotAsync, stoppingToken);
        using var timer = new PeriodicTimer(Tick, clock);
        for (var tick = 1; await timer.WaitForNextTickAsync(stoppingToken); tick++)
        {
            await SafelyAsync("bot", EnsureBotAsync, stoppingToken);
            if (!_running)
            {
                continue;
            }

            await SafelyAsync("counters", ct => CountingAsync(() => WithScope<DiscordStatsService>(s => s.FlushAsync(ct)), ct), stoppingToken);
            await SafelyAsync("daily", async ct =>
            {
                await using var scope = scopes.CreateAsyncScope();
                var zone = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Workspaces.AsNoTracking().Select(w => w.TimeZone).FirstAsync(ct);
                await DailyAsync(Domain.Streams.WorkspaceTime.ToLocal(clock.GetUtcNow(), zone).Date, ct);
            }, stoppingToken);
            if (tick % 5 == 0)
            {
                await SafelyAsync("refresh", RefreshAsync, stoppingToken);
                await SafelyAsync("history", RecountTodayAsync, stoppingToken);
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        if (_running)
        {
            await gateway.StopAsync(cancellationToken);
        }
    }

    /// <summary>Starts the bot when Discord is connected and configured, stops it when it is not (also used by "Restart bot").</summary>
    public async Task EnsureBotAsync(CancellationToken cancellationToken)
    {
        var started = false;
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var token = configuration["Discord:BotToken"];
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var guildId = await db.Integrations.AsNoTracking()
                .Where(i => i.Provider == Providers.Discord && i.State == IntegrationStates.Connected).Select(i => i.ExternalAccountId).FirstOrDefaultAsync(cancellationToken);
            var wanted = guildId is not null && !string.IsNullOrWhiteSpace(token);
            if (string.IsNullOrWhiteSpace(token) && !_toldNotConfigured)
            {
                _toldNotConfigured = true;
                LogNotConfigured();
            }

            if (wanted && !_running)
            {
                if (!_subscribed)
                {
                    gateway.Received += OnReceivedAsync;
                    _subscribed = true;
                }

                await gateway.StartAsync(token!, guildId!, cancellationToken);
                _running = true;
                started = true;
            }
            else if (!wanted && _running)
            {
                await gateway.StopAsync(cancellationToken);
                _running = false;
            }
        }
        finally
        {
            _gate.Release();
        }

        if (started)
        {
            // Messages sent while the bot was off still count: refresh the channel list first (so channels the bot only
            // just got access to are included), then recount the 14 days the Overview chart shows. This runs outside the
            // gate and on the service's own token, so "Restart bot" answers as soon as the bot is back.
            var stopping = _stopping;
            _startup = Task.Run(async () =>
            {
                await SafelyAsync("refresh", RefreshAsync, stopping);
                await SafelyAsync("history", ct => CountingAsync(() => WithScope<DiscordHistoryService>(h => h.RecountAsync(14, ct)), ct), stopping);
            }, CancellationToken.None);
        }
    }

    /// <summary>"Restart bot": dispose and reconnect the client.</summary>
    public async Task RestartAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_running)
            {
                await gateway.StopAsync(cancellationToken);
                _running = false;
            }
        }
        finally
        {
            _gate.Release();
        }

        await EnsureBotAsync(cancellationToken);
    }

    /// <summary>Once per workspace day: the schedule post is refreshed so "today" moves on.</summary>
    public async Task DailyAsync(DateOnly day, CancellationToken cancellationToken)
    {
        if (_lastDay == day)
        {
            return;
        }

        _lastDay = day;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await DiscordSchedule.QueueAsync(db, clock.GetUtcNow(), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    private DateOnly? _lastDay;

    /// <summary>The 5-minute refresh, run now.</summary>
    public async Task RefreshNowAsync(CancellationToken cancellationToken)
    {
        await SafelyAsync("refresh", RefreshAsync, cancellationToken);
        await SafelyAsync("history", RecountTodayAsync, cancellationToken);
    }

    private Task RecountTodayAsync(CancellationToken cancellationToken) =>
        CountingAsync(() => WithScope<DiscordHistoryService>(h => h.RecountAsync(1, cancellationToken)), cancellationToken);

    private async Task CountingAsync(Func<Task> work, CancellationToken cancellationToken)
    {
        await _counts.WaitAsync(cancellationToken);
        try
        {
            await work();
        }
        finally
        {
            _counts.Release();
        }
    }

    private async Task OnReceivedAsync(DiscordGatewayEvent e)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DiscordEventHandler>().HandleAsync(e, CancellationToken.None);
        }
        catch (Exception error)
        {
            LogEventFailed(error, e.GetType().Name);
        }
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var guildId = await DiscordConnectService.ConnectedGuildAsync(db, cancellationToken);
        var refresh = scope.ServiceProvider.GetRequiredService<DiscordRefreshService>();
        // Guarded: a kicked bot or a revoked token turns the integration amber here, not only on the next post (review I3).
        await DiscordConnection.GuardAsync(db, scope.ServiceProvider.GetRequiredService<IDiscordApi>(), () => refresh.RefreshAsync(guildId, cancellationToken), cancellationToken);
        await refresh.ApplyDefaultsAsync(cancellationToken);
    }

    private async Task WithScope<T>(Func<T, Task> work)
        where T : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        await work(scope.ServiceProvider.GetRequiredService<T>());
    }

    /// <summary>A failing chore is logged and tried again on the next tick; it never stops the host.</summary>
    private async Task SafelyAsync(string what, Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await work(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            LogFailed(e, what);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Discord is not configured: TC Bot stays offline until Discord__BotToken is set")]
    private partial void LogNotConfigured();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Discord {What} failed; trying again on the next tick")]
    private partial void LogFailed(Exception error, string what);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Handling Discord {Event} failed")]
    private partial void LogEventFailed(Exception error, string @event);
}
