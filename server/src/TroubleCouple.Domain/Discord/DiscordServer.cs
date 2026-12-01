namespace TroubleCouple.Domain.Discord;

/// <summary>The connected server (one row), refreshed every 5 minutes.</summary>
public sealed class DiscordGuild
{
    public string GuildId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? IconUrl { get; set; }

    public int BoostTier { get; set; }

    public int BoostCount { get; set; }

    public DateTimeOffset CreatedAtDiscord { get; set; }

    public int MemberCount { get; set; }

    /// <summary>"Online now": Discord's approximate presence count (no presence intent).</summary>
    public int ApproximatePresenceCount { get; set; }

    public DateTimeOffset RefreshedAt { get; set; }

    /// <summary>The largest file the bot may attach (D31 share): 10 MB, 50 MB at boost level 2, 100 MB at level 3.</summary>
    public long UploadLimitBytes => BoostTier switch
    {
        >= 3 => 100L * 1024 * 1024,
        2 => 50L * 1024 * 1024,
        _ => 10L * 1024 * 1024,
    };
}

public static class DiscordChannelTypes
{
    public const string Text = "text";
    public const string Voice = "voice";
    public const string Announcement = "announcement";
    public const string Stage = "stage";
    public const string Category = "category";

    public static readonly IReadOnlyList<string> All = [Text, Voice, Announcement, Stage, Category];
}

public sealed class DiscordChannel
{
    public string ChannelId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = DiscordChannelTypes.Text;

    /// <summary>The category channel it sits in.</summary>
    public string? ParentId { get; set; }

    public int Position { get; set; }

    public int VoiceMemberCount { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class DiscordRole
{
    public string RoleId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int Color { get; set; }

    public int MemberCount { get; set; }

    public int Position { get; set; }

    public bool Managed { get; set; }

    /// <summary>Shown separately in Discord's member list.</summary>
    public bool Hoist { get; set; }

    /// <summary>Anyone can @mention the role.</summary>
    public bool Mentionable { get; set; }

    /// <summary>D7c: the managed role of Discord's own Twitch integration.</summary>
    public bool SyncedWithTwitch { get; set; }
}

/// <summary>Server totals per day (workspace time). Message text is never stored (D17).</summary>
public sealed class DiscordDailyStats
{
    public DateOnly Date { get; set; }

    public int MemberCount { get; set; }

    public int Joins { get; set; }

    public int Leaves { get; set; }

    public int Messages { get; set; }

    public int AutomodBlocks { get; set; }
}

public sealed class DiscordChannelDailyStats
{
    public DateOnly Date { get; set; }

    public string ChannelId { get; set; } = string.Empty;

    public int Messages { get; set; }
}
