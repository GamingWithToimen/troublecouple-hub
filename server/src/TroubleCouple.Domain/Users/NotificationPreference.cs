namespace TroubleCouple.Domain.Users;

public static class NotificationChannels
{
    public const string InApp = "in_app";
    public const string Email = "email";
    public const string DiscordDm = "discord_dm";

    public static readonly IReadOnlyList<string> All = [InApp, Email, DiscordDm];
}

public static class NotificationEvents
{
    public static readonly IReadOnlyList<string> All =
    [
        "stream_starts_soon", "new_follower", "new_subscriber", "new_clip",
        "automod_held", "session_joined", "integration_attention", "weekly_report",
    ];
}

/// <summary>One cell of the notification matrix: event × channel (database.md §3.1).</summary>
public sealed class NotificationPreference
{
    private NotificationPreference(Guid userId, string eventType, string channel, bool enabled) =>
        (UserId, EventType, Channel, Enabled) = (userId, eventType, channel, enabled);

    public Guid UserId { get; private set; }

    public string EventType { get; private set; }

    public string Channel { get; private set; }

    public bool Enabled { get; set; }

    // Prototype defaults (In-app, Email, Discord DM). There is no email in v1 (D18b): email is off, and events that
    // only reached you by email now go to In-app and Discord DM instead.
    private static readonly Dictionary<string, (bool InApp, bool DiscordDm)> Defaults = new()
    {
        ["stream_starts_soon"] = (true, true),
        ["new_follower"] = (true, false),
        ["new_subscriber"] = (true, true),
        ["new_clip"] = (true, false),
        ["automod_held"] = (true, true),
        ["session_joined"] = (true, false),
        ["integration_attention"] = (true, true),
        ["weekly_report"] = (true, true),
    };

    public static IReadOnlyList<NotificationPreference> DefaultsFor(Guid userId) =>
        [.. NotificationEvents.All.SelectMany(e => new[]
        {
            new NotificationPreference(userId, e, NotificationChannels.InApp, Defaults[e].InApp),
            new NotificationPreference(userId, e, NotificationChannels.Email, false),
            new NotificationPreference(userId, e, NotificationChannels.DiscordDm, Defaults[e].DiscordDm),
        })];
}
