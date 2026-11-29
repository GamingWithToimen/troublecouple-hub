using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Outbox;

public static class OutboxStatuses
{
    public const string Pending = "pending";
    public const string Processing = "processing";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";

    public static readonly IReadOnlyList<string> All = [Pending, Processing, Succeeded, Failed];
}

/// <summary>
/// A platform write saved in the same transaction as the change that caused it (ADR-003). The processor delivers it
/// with backoff: 1 min, 5 min, 15 min, 1 h, then failed (integrations.md §5).
/// </summary>
public sealed class OutboxMessage : Entity
{
    public static readonly IReadOnlyList<TimeSpan> Backoff = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)];

    private OutboxMessage()
    {
    }

    public string Type { get; private set; } = string.Empty;

    public string? AggregateType { get; private set; }

    public Guid? AggregateId { get; private set; }

    public string Payload { get; private set; } = "{}";

    public string Status { get; private set; } = OutboxStatuses.Pending;

    public int Attempts { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public string? LastError { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    /// <param name="delay">Decision D16: Delete and Disconnect wait for the 7-second Undo window.</param>
    public static OutboxMessage Create(string type, string? aggregateType, Guid? aggregateId, string payloadJson, DateTimeOffset now, TimeSpan? delay = null) =>
        new()
        {
            Type = type,
            AggregateType = aggregateType,
            AggregateId = aggregateId,
            Payload = payloadJson,
            CreatedAt = now,
            NextAttemptAt = now + (delay ?? TimeSpan.Zero),
        };

    public void Succeed(DateTimeOffset now)
    {
        Attempts++;
        Status = OutboxStatuses.Succeeded;
        ProcessedAt = now;
        LastError = null;
    }

    /// <summary>Twitch refused the request itself (for example 400): retrying would give the same answer.</summary>
    public void FailPermanently(string error, DateTimeOffset now)
    {
        Attempts++;
        Status = OutboxStatuses.Failed;
        ProcessedAt = now;
        LastError = error;
    }

    /// <summary>A transient failure: try again later, or give up after the last backoff step. Returns true when it gave up.</summary>
    public bool RetryLater(string error, DateTimeOffset now)
    {
        Attempts++;
        LastError = error;
        if (Attempts > Backoff.Count)
        {
            Status = OutboxStatuses.Failed;
            ProcessedAt = now;
            return true;
        }

        Status = OutboxStatuses.Pending;
        NextAttemptAt = now + Backoff[Attempts - 1];
        return false;
    }

    /// <summary>The provider asked us to wait (rate limit): try again then, without using up an attempt.</summary>
    public void Postpone(DateTimeOffset until, string reason)
    {
        Status = OutboxStatuses.Pending;
        NextAttemptAt = until;
        LastError = reason;
    }

    /// <summary>"Sync now" / "Retry": deliver at once, with a fresh set of attempts.</summary>
    public void RetryNow(DateTimeOffset now)
    {
        Status = OutboxStatuses.Pending;
        Attempts = 0;
        NextAttemptAt = now;
        ProcessedAt = null;
    }
}
