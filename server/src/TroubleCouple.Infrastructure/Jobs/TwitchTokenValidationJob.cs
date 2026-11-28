using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Common;
using TroubleCouple.Application.Integrations;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>Twitch requires apps to validate their tokens every hour (integrations.md §1.4).</summary>
public sealed partial class TwitchTokenValidationJob(IServiceScopeFactory scopes, IConfiguration configuration, ILogger<TwitchTokenValidationJob> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<TwitchIntegrationService>().SyncAsync(stoppingToken);
            }
            catch (NotFoundException)
            {
                // Twitch was never connected: nothing to validate.
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(e);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Hourly Twitch token validation failed; trying again next hour")]
    private partial void LogFailed(Exception error);
}
