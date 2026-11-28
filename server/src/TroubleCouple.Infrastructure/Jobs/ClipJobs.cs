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
            await RunAsync("clips", s => s.SyncRecentAsync(stoppingToken));
            if (tick % 6 == 0)
            {
                await RunAsync("highlights", s => s.SyncHighlightsAsync(stoppingToken));
            }

            var (today, time) = WorkspaceTime.ToLocal(clock.GetUtcNow(), Zone);
            if (time.Hour == 3 && fullRefreshDone != today)
            {
                fullRefreshDone = today;
                await RunAsync("all clip views", async s => { await s.RefreshViewsAsync(true, stoppingToken); return new ClipSyncResult(0, 0); });
            }
            else if (tick % 12 == 0)
            {
                await RunAsync("clip views", async s => { await s.RefreshViewsAsync(false, stoppingToken); return new ClipSyncResult(0, 0); });
            }
        }
    }

    private async Task RunAsync(string what, Func<ClipSyncService, Task<ClipSyncResult>> work)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await work(scope.ServiceProvider.GetRequiredService<ClipSyncService>());
        }
        catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
        {
            LogFailed(what, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Syncing {What} from Twitch failed; trying again in 5 minutes")]
    private partial void LogFailed(string what, Exception error);
}
