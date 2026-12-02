using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Users;

/// <summary>
/// One notification for one user (database.md §3.1). The title is plain text spans as jsonb, never HTML. A row also exists
/// when only the Discord DM cell is on (<see cref="InApp"/> false), so <see cref="DedupeKey"/> covers both channels.
/// </summary>
public sealed class Notification : Entity
{
    private Notification()
    {
    }

    public Guid UserId { get; private set; }

    public string Type { get; private set; } = string.Empty;

    public string Icon { get; private set; } = string.Empty;

    public string TitleJson { get; private set; } = "[]";

    public string Link { get; private set; } = string.Empty;

    public string? DedupeKey { get; private set; }

    public bool InApp { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? ReadAt { get; private set; }

    public static Notification Create(Guid userId, string type, string icon, string titleJson, string link, string? dedupeKey, bool inApp, DateTimeOffset now) =>
        new()
        {
            UserId = userId,
            Type = AllowedValues.OneOf(type, NotificationEvents.All, nameof(type)),
            Icon = icon,
            TitleJson = titleJson,
            Link = link,
            DedupeKey = dedupeKey,
            InApp = inApp,
            CreatedAt = now,
        };
}
