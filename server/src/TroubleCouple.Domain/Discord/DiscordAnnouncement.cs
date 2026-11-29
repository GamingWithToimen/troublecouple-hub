using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Discord;

public static class DiscordAnnouncementStatuses
{
    public const string Pending = "pending";
    public const string Posted = "posted";
    public const string Failed = "failed";

    public static readonly IReadOnlyList<string> All = [Pending, Posted, Failed];
}

/// <summary>An announcement posted from the hub (database.md §3.7); delivered through the outbox.</summary>
public sealed class DiscordAnnouncement : Entity
{
    private DiscordAnnouncement()
    {
    }

    public string ChannelId { get; private set; } = string.Empty;

    public string Mention { get; private set; } = DiscordMention.None;

    public string Message { get; private set; } = string.Empty;

    public Guid? PostedByUserId { get; private set; }

    public string Status { get; private set; } = DiscordAnnouncementStatuses.Pending;

    public string? DiscordMessageId { get; private set; }

    public string? Error { get; private set; }

    /// <summary>The modal's Idempotency-Key: a double submit returns this row instead of posting twice.</summary>
    public string? IdempotencyKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? PostedAt { get; private set; }

    public static DiscordAnnouncement Create(string channelId, string mention, string message, Guid? userId, DateTimeOffset now, string? idempotencyKey = null)
    {
        var text = message?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw new DomainValidationException("message", "Write a message first");
        }

        if (text.Length > DiscordTemplate.MaxLength)
        {
            throw new DomainValidationException("message", "Keep it under 2,000 characters");
        }

        return new DiscordAnnouncement
        {
            ChannelId = channelId,
            Mention = DiscordMention.Parse(mention).Value,
            Message = text,
            PostedByUserId = userId,
            CreatedAt = now,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim()[..Math.Min(idempotencyKey.Trim().Length, 100)],
        };
    }

    public void MarkPosted(string messageId, DateTimeOffset now)
    {
        Status = DiscordAnnouncementStatuses.Posted;
        DiscordMessageId = messageId;
        PostedAt = now;
        Error = null;
    }

    public void MarkFailed(string error)
    {
        Status = DiscordAnnouncementStatuses.Failed;
        Error = error.Length > 500 ? error[..500] : error;
    }
}
