using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Community;

/// <summary>A chat message Twitch AutoMod held for review (D11: Twitch only). The text is purged 30 days after resolution (D17).</summary>
public sealed class ModerationQueueItem : Entity
{
    /// <summary>Twitch drops a hold after about five minutes.</summary>
    public static readonly TimeSpan HoldLifetime = TimeSpan.FromMinutes(5);

    private ModerationQueueItem()
    {
    }

    public string Platform { get; private set; } = ModerationPlatforms.Twitch;

    public string ExternalMessageId { get; private set; } = string.Empty;

    public Guid? MemberId { get; private set; }

    /// <summary>The author's Twitch user id, for the Deny timeout.</summary>
    public string? AuthorTwitchUserId { get; private set; }

    public string AuthorName { get; private set; } = string.Empty;

    public string MessageText { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public DateTimeOffset HeldAt { get; private set; }

    public string Status { get; private set; } = QueueStatuses.Pending;

    public Guid? ResolvedByUserId { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public static ModerationQueueItem Hold(
        string externalMessageId, Guid? memberId, string authorName, string text, string reason, DateTimeOffset heldAt, string? authorTwitchUserId = null) =>
        new()
        {
            ExternalMessageId = externalMessageId,
            MemberId = memberId,
            AuthorTwitchUserId = authorTwitchUserId,
            AuthorName = authorName,
            MessageText = text,
            Reason = reason,
            HeldAt = heldAt,
        };

    public bool IsExpired(DateTimeOffset now) => Status == QueueStatuses.Pending && now - HeldAt > HoldLifetime;

    public void Resolve(string status, Guid? userId, DateTimeOffset now)
    {
        if (status == QueueStatuses.Pending)
        {
            throw new ArgumentException("Resolve to allowed, denied or expired.", nameof(status));
        }

        AllowedValues.OneOf(status, QueueStatuses.All, nameof(status));
        if (Status != QueueStatuses.Pending)
        {
            throw new InvalidOperationException($"This message was already {Status}.");
        }

        Status = status;
        ResolvedByUserId = userId;
        ResolvedAt = now;
    }

    public void PurgeText() => MessageText = string.Empty;
}
