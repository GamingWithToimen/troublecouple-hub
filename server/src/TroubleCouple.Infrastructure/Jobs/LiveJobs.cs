using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Analytics;
using TroubleCouple.Application.Live;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>One viewer sample per minute while live (integrations.md §1.4): the only viewer history there is.</summary>
public sealed partial class LivePoller(IServiceScopeFactory scopes, LiveTracker tracker, IConfiguration configuration, ILogger<LivePoller> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (tracker.Current is null)
            {
                continue;
            }

            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<LiveStreamService>().RecordSampleAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Viewer sample failed; trying again next minute")]
    private partial void LogFailed(Exception error);
}

/// <summary>At 00:05 workspace time: snapshot the day that just ended (database.md §3.3).</summary>
public sealed partial class DailySnapshotJob(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration configuration, ILogger<DailySnapshotJob> logger) : BackgroundService
{
    private const string Zone = "Europe/Amsterdam";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = clock.GetUtcNow();
            var (today, _) = WorkspaceTime.ToLocal(now, Zone);
            var next = WorkspaceTime.ToUtc(today, new TimeOnly(0, 5), Zone);
            if (next <= now)
            {
                next = WorkspaceTime.ToUtc(today.AddDays(1), new TimeOnly(0, 5), Zone);
            }

            await Task.Delay(next - now, clock, stoppingToken);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var (day, _) = WorkspaceTime.ToLocal(clock.GetUtcNow(), Zone);
                await scope.ServiceProvider.GetRequiredService<DailySnapshotService>().SnapshotAsync(day.AddDays(-1), stoppingToken);
            }
            catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
            {
                LogFailed(e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Daily snapshot failed; it runs again tomorrow")]
    private partial void LogFailed(Exception error);
}
