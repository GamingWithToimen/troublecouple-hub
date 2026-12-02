using TroubleCouple.Domain.Outbox;

namespace TroubleCouple.Application.Abstractions;

/// <summary>Not now: the outbox delivers the message at <see cref="Until"/> without counting an attempt.</summary>
public sealed class OutboxPostponedException(DateTimeOffset until, string reason) : Exception(reason)
{
    public DateTimeOffset Until { get; } = until;
}

/// <summary>Delivers one kind of outbox message (ADR-003). Throw to retry; return to mark it done.</summary>
public interface IOutboxHandler
{
    string Type { get; }

    Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);

    /// <summary>Called when the message gives up (Twitch refused it, or it ran out of retries).</summary>
    Task OnFailedAsync(OutboxMessage message, string error, CancellationToken cancellationToken) => Task.CompletedTask;
}
