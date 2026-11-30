using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Community;

/// <summary>One item of the community activity feed; <see cref="SourceEventId"/> makes redelivered EventSub messages harmless.</summary>
public sealed class ActivityEvent : Entity
{
    private ActivityEvent()
    {
    }

    public string Type { get; private set; } = string.Empty;

    public Guid? MemberId { get; private set; }

    public string ActorName { get; private set; } = string.Empty;

    /// <summary>jsonb: months, count, viewers, tier.</summary>
    public string Data { get; private set; } = "{}";

    public DateTimeOffset OccurredAt { get; private set; }

    public string SourceEventId { get; private set; } = string.Empty;

    public static ActivityEvent Create(string type, Guid? memberId, string actorName, string? dataJson, DateTimeOffset occurredAt, string sourceEventId) =>
        new()
        {
            Type = AllowedValues.OneOf(type, ActivityTypes.All, nameof(type)),
            MemberId = memberId,
            ActorName = actorName,
            Data = string.IsNullOrWhiteSpace(dataJson) ? "{}" : dataJson,
            OccurredAt = occurredAt,
            SourceEventId = sourceEventId,
        };
}
