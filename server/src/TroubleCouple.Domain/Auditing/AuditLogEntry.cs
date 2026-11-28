using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Auditing;

/// <summary>Append-only record of who did what (architecture.md §8). <c>UserId</c> null means the system.</summary>
public sealed class AuditLogEntry : Entity
{
    private AuditLogEntry(Guid? userId, string action, string? entityType, string? entityId, string? detailsJson, DateTimeOffset occurredAt) =>
        (UserId, Action, EntityType, EntityId, DetailsJson, OccurredAt) = (userId, action, entityType, entityId, detailsJson, occurredAt);

    public Guid? UserId { get; private set; }

    public string Action { get; private set; }

    public string? EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public string? DetailsJson { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditLogEntry Record(Guid? userId, string action, DateTimeOffset occurredAt, string? entityType = null, string? entityId = null, string? detailsJson = null) =>
        new(userId, Guard.RequiredText(action, 64, nameof(action)), entityType, entityId, detailsJson, occurredAt);
}
