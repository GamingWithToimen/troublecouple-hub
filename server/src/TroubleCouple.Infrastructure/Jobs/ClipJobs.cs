using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Clips;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>
/// Clip sync cadence (integrations.md §1): recent clips every 5 minutes, highlights every 30, views of clips under
/// 30 days every hour, and of every clip once a day at 03:00 Amsterdam time. Twitch problems are logged and retried
/// on the next tick.
/// </summary>
public sealed partial class ClipJobs(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration configuration, ILogger<ClipJobs> logger) : BackgroundService
{
    private const string Zone = "Europe/Amsterdam";
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(Tick, clock);
        DateOnly? fullRefreshDone = null;
        for (var tick = 0; await timer.WaitForNextTickAsync(stoppingToken); tick++)
        {
            await RunSafelyAsync("clips", s => s.SyncRecentAsync(stoppingToken), stoppingToken);
            if (tick % 6 == 0)
            {
                await RunSafelyAsync("highlights", s => s.SyncHighlightsAsync(stoppingToken), stoppingToken);
            }

            var (today, time) = WorkspaceTime.ToLocal(clock.GetUtcNow(), Zone);
            if (time.Hour == 3 && fullRefreshDone != today)
            {
                fullRefreshDone = today;
                await RunSafelyAsync("all clip views", async s => { await s.RefreshViewsAsync(true, stoppingToken); return new ClipSyncResult(0, 0); }, stoppingToken);
            }
            else if (tick % 12 == 0)
            {
                await RunSafelyAsync("clip views", async s => { await s.RefreshViewsAsync(false, stoppingToken); return new ClipSyncResult(0, 0); }, stoppingToken);
            }
        }
    }

    /// <summary>
    /// Runs one sync step and never lets it escape: an exception leaving <see cref="ExecuteAsync"/> would stop the whole
    /// API host. Returns false when the step failed (logged; the next tick tries again).
    /// </summary>
    public async Task<bool> RunSafelyAsync(string what, Func<ClipSyncService, Task<ClipSyncResult>> work, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await work(scope.ServiceProvider.GetRequiredService<ClipSyncService>());
            return true;
        }
        catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
        {
            LogFailed(what, e);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogCrashed(what, e);
        }

        return false;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Syncing {What} from Twitch failed; trying again in 5 minutes")]
    private partial void LogFailed(string what, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Syncing {What} failed unexpectedly; trying again in 5 minutes")]
    private partial void LogCrashed(string what, Exception error);
}
