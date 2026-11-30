using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Community;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>
/// Community cadence: chat counts written every minute, watch time sampled every 5 minutes while live (D7b), and the
/// member list synced from Twitch and Discord at start and every 15 minutes, and the AutoMod queue purged daily (D17). Failures are logged and retried next tick.
/// </summary>
public sealed partial class CommunityJobs(IServiceScopeFactory scopes, CommunityChatCounter chat, TimeProvider clock, IConfiguration configuration, ILogger<CommunityJobs> logger)
    : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        await SafelyAsync("member sync", sp => sp.GetRequiredService<CommunitySyncService>().SyncAsync(stoppingToken), stoppingToken);
        await SafelyAsync("queue purge", sp => sp.GetRequiredService<ModerationQueueService>().PurgeAsync(stoppingToken), stoppingToken);
        using var timer = new PeriodicTimer(Tick, clock);
        for (var tick = 1; await timer.WaitForNextTickAsync(stoppingToken); tick++)
        {
            await SafelyAsync("chat counts", sp => chat.FlushAsync(sp.GetRequiredService<AppDbContext>(), stoppingToken), stoppingToken);
            if (tick % 5 == 0)
            {
                await SafelyAsync("chatter sample", sp => sp.GetRequiredService<ChatterSampler>().SampleAsync(stoppingToken), stoppingToken);
            }

            if (tick % (24 * 60) == 0)
            {
                await SafelyAsync("queue purge", sp => sp.GetRequiredService<ModerationQueueService>().PurgeAsync(stoppingToken), stoppingToken);
            }

            if (tick % 15 == 0)
            {
                await SafelyAsync("member sync", sp => sp.GetRequiredService<CommunitySyncService>().SyncAsync(stoppingToken), stoppingToken);
            }
        }
    }

    private async Task SafelyAsync(string what, Func<IServiceProvider, Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await work(scope.ServiceProvider);
        }
        catch (Exception e) when (e is TwitchApiException or TwitchNotConnectedException)
        {
            LogFailed(what, e);
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogCrashed(what, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Community {What} failed on Twitch; trying again next tick")]
    private partial void LogFailed(string what, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Community {What} failed unexpectedly; trying again next tick")]
    private partial void LogCrashed(string what, Exception error);
}
