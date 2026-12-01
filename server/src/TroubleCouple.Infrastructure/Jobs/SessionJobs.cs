using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Sessions;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>Every minute: reminders for sessions that start within 30 minutes. A failing tick is logged and tried again.</summary>
public sealed partial class SessionJobs(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration configuration, ILogger<SessionJobs> logger) : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(Tick, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<SessionNotifications>().QueueRemindersAsync(stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(e);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session reminders failed; trying again next minute")]
    private partial void LogFailed(Exception error);
}
