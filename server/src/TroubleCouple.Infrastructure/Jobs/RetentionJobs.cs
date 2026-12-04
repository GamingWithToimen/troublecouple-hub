using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Retention;

namespace TroubleCouple.Infrastructure.Jobs;

/// <summary>Once a day, starting 5 minutes after the API starts: the retention table (database.md §6). A failing run is logged and tried again the next day.</summary>
public sealed partial class RetentionJobs(IServiceScopeFactory scopes, TimeProvider clock, IConfiguration configuration, ILogger<RetentionJobs> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRun = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Tick = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Jobs:Enabled", true))
        {
            return;
        }

        await Task.Delay(FirstRun, clock, stoppingToken);
        using var timer = new PeriodicTimer(Tick, clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var r = await scope.ServiceProvider.GetRequiredService<RetentionService>().RunAsync(stoppingToken);
                LogDone(r.Samples, r.HeldTexts, r.Activity, r.Audit, r.Notifications, r.Streams);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogFailed(e);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention: {Samples} viewer samples, {HeldTexts} held texts, {Activity} activity events, {Audit} audit entries, {Notifications} notifications, {Streams} deleted streams removed")]
    private partial void LogDone(int samples, int heldTexts, int activity, int audit, int notifications, int streams);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Retention run failed; trying again tomorrow")]
    private partial void LogFailed(Exception error);
}
