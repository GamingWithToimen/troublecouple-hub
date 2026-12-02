using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Users;

/// <summary>Appearance and quiet hours, one row per user (database.md §3.1). Persisted per user (roadmap Phase 3).</summary>
public sealed class UserPreferences : IAuditable
{
    public static readonly IReadOnlyList<string> Themes = ["midnight", "oled"];
    public static readonly IReadOnlyList<string> Accents = ["purple", "blue", "cyan", "magenta"];
    public static readonly IReadOnlyList<string> Densities = ["comfortable", "compact"];

    public const int MaxDmRecipients = 2;

    private UserPreferences(Guid userId) => UserId = userId;

    public Guid UserId { get; private set; }

    public string Theme { get; private set; } = "midnight";

    public string Accent { get; private set; } = "purple";

    public string Density { get; private set; } = "comfortable";

    public bool SidebarCollapsed { get; private set; }

    public bool QuietHoursEnabled { get; private set; } = true;

    public TimeOnly QuietHoursStart { get; private set; } = new(1, 0);

    public TimeOnly QuietHoursEnd { get; private set; } = new(9, 0);

    /// <summary>D33: the Discord users who get this user's notification DMs.</summary>
    public List<string> DmRecipientIds { get; private set; } = [];

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static UserPreferences CreateDefault(Guid userId) => new(userId);

    public void Update(string theme, string accent, string density, bool sidebarCollapsed)
    {
        Theme = AllowedValues.OneOf(theme, Themes, nameof(theme));
        Accent = AllowedValues.OneOf(accent, Accents, nameof(accent));
        Density = AllowedValues.OneOf(density, Densities, nameof(density));
        SidebarCollapsed = sidebarCollapsed;
    }

    public void SetDmRecipients(IEnumerable<string> discordUserIds) => DmRecipientIds = [.. discordUserIds.Distinct()];

    public void SetQuietHours(bool enabled) => QuietHoursEnabled = enabled;
}
