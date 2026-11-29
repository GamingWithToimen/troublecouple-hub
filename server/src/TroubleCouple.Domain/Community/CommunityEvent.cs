using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Community;

/// <summary>An upcoming community event ("Upcoming community events"); a Discord event is mirrored as a Discord scheduled event.</summary>
public sealed class CommunityEvent : Entity, IAuditable
{
    public const int NameMaxLength = 80;

    private CommunityEvent()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string Type { get; private set; } = CommunityEventTypes.StreamEvent;

    public DateTimeOffset StartsAt { get; private set; }

    public Guid? StreamId { get; private set; }

    public Guid? GamingSessionId { get; private set; }

    public string? DiscordScheduledEventId { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static CommunityEvent Create(string? name, string? type, DateTimeOffset startsAt, Guid? userId, DateTimeOffset now)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > NameMaxLength)
        {
            throw new DomainValidationException("name", trimmed.Length == 0 ? "Name the event" : "Keep the name under 80 characters");
        }

        if (type is null || !CommunityEventTypes.All.Contains(type))
        {
            throw new DomainValidationException("type", "Choose Discord event, Stream event or Gaming session");
        }

        if (startsAt <= now)
        {
            throw new DomainValidationException("time", "Pick a time in the future");
        }

        return new CommunityEvent { Name = trimmed, Type = type, StartsAt = startsAt, CreatedByUserId = userId };
    }

    public void SetDiscordEventId(string id) => DiscordScheduledEventId = id;
}
