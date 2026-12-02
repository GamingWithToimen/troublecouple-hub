using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Infrastructure.Outbox;

/// <summary>
/// Delivers outbox messages (ADR-003, ADR-011). Rows are claimed with FOR UPDATE SKIP LOCKED and leased for five
/// minutes, so two API instances never send the same message and a crash only delays it.
/// </summary>
public sealed partial class OutboxProcessor(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OutboxProcessor> logger)
{
    private const int BatchSize = 10;
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);

    /// <summary>Delivers every due message once. Returns how many were handled (succeeded, retried or failed).</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var ids = await ClaimAsync(cancellationToken);
        foreach (var id in ids)
        {
            await DeliverAsync(id, cancellationToken);
        }

        return ids.Count;
    }

    private async Task<List<Guid>> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = clock.GetUtcNow();
        var leaseUntil = now + Lease;
        return await db.Database.SqlQuery<Guid>($"""
            UPDATE outbox_messages SET status = 'processing', next_attempt_at = {leaseUntil}
            WHERE id IN (
                SELECT id FROM outbox_messages
                WHERE status IN ('pending', 'processing') AND next_attempt_at <= {now}
                ORDER BY next_attempt_at
                LIMIT {BatchSize}
                FOR UPDATE SKIP LOCKED)
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);
    }

    private async Task DeliverAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.OutboxMessages.SingleAsync(m => m.Id == id, cancellationToken);
        var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().SingleOrDefault(h => h.Type == message.Type);
        if (handler is null)
        {
            message.FailPermanently($"No handler for {message.Type}", clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        try
        {
            await handler.HandleAsync(message, cancellationToken);
            message.Succeed(clock.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken);
            await NotifyAsync(scope.ServiceProvider, message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // The handler's scope may hold half-applied changes: record the outcome on a clean context.
            await RecordFailureAsync(id, e, cancellationToken);
        }
    }

    private async Task RecordFailureAsync(Guid id, Exception error, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var message = await db.OutboxMessages.SingleAsync(m => m.Id == id, cancellationToken);
        var now = clock.GetUtcNow();
        var text = Truncate(error.Message);
        if (error is OutboxPostponedException postponed)
        {
            message.Postpone(postponed.Until, text);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        if (error is DiscordRateLimitedException limited)
        {
            message.Postpone(now + limited.RetryAfter, text);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        var gaveUp = error is TwitchApiException { IsTransient: false } or DiscordApiException { IsTransient: false } or DiscordNotConnectedException
            ? Fail(message, text, now)
            : message.RetryLater(text, now);
        if (error is not (TwitchApiException or TwitchNotConnectedException or DiscordApiException or DiscordNotConnectedException))
        {
            LogUnexpected(error, message.Type, message.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        if (gaveUp)
        {
            LogGaveUp(message.Type, message.Id, text);
            var handler = scope.ServiceProvider.GetServices<IOutboxHandler>().Single(h => h.Type == message.Type);
            await handler.OnFailedAsync(message, text, cancellationToken);
            await NotifyAsync(scope.ServiceProvider, message, cancellationToken);
        }
    }

    /// <summary>Browsers showing the stream refresh its sync status right away (architecture.md §7).</summary>
    private static Task NotifyAsync(IServiceProvider services, OutboxMessage message, CancellationToken cancellationToken) =>
        message.AggregateType == "stream" && message.AggregateId is { } id
            ? services.GetRequiredService<ILiveNotifier>().StreamSyncChangedAsync(id, cancellationToken)
            : Task.CompletedTask;

    private static bool Fail(OutboxMessage message, string error, DateTimeOffset now)
    {
        message.FailPermanently(error, now);
        return true;
    }

    private static string Truncate(string text) => text.Length <= 500 ? text : text[..500];

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox {Type} {Id} failed unexpectedly")]
    private partial void LogUnexpected(Exception error, string type, Guid id);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox {Type} {Id} gave up: {Error}")]
    private partial void LogGaveUp(string type, Guid id, string error);
}

/// <summary>Runs the processor every five seconds unless Outbox:Enabled is false (tests drive it by hand).</summary>
public sealed partial class OutboxWorker(OutboxProcessor processor, IConfiguration configuration, ILogger<OutboxWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Outbox:Enabled", true))
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                while (await processor.RunOnceAsync(stoppingToken) > 0)
                {
                    // Keep going while there is a backlog.
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogCycleFailed(e);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox cycle failed; retrying on the next tick")]
    private partial void LogCycleFailed(Exception error);
}
