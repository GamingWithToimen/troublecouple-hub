using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Streams;

/// <summary>A Twitch category (game) the hub has seen in a search or used on a stream (database.md §3.3).</summary>
public sealed class Category : Entity, IAuditable
{
    private Category()
    {
    }

    public string TwitchCategoryId { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string BoxArtUrl { get; private set; } = string.Empty;

    public DateTimeOffset LastSeenAt { get; private set; }

    /// <summary>Last time a stream used it; the most recent ones are shown first in the picker (B8).</summary>
    public DateTimeOffset? LastUsedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static Category Create(string twitchCategoryId, string name, string boxArtUrl, DateTimeOffset now) =>
        new() { TwitchCategoryId = twitchCategoryId, Name = name, BoxArtUrl = boxArtUrl, LastSeenAt = now };

    public void Refresh(string name, string boxArtUrl, DateTimeOffset now)
    {
        Name = name;
        BoxArtUrl = boxArtUrl;
        LastSeenAt = now;
    }

    public void MarkUsed(DateTimeOffset now) => LastUsedAt = now;
}
