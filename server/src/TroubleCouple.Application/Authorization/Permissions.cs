namespace TroubleCouple.Application.Authorization;

/// <summary>Permission names used as authorization policies (api.md "Permission" column).</summary>
public static class Permissions
{
    public const string StreamsRead = "streams.read";
    public const string StreamsWrite = "streams.write";
    public const string ClipsRead = "clips.read";
    public const string ClipsWrite = "clips.write";
    public const string CommunityRead = "community.read";
    public const string CommunityWrite = "community.write";
    public const string CommunityBan = "community.ban";
    public const string CommunityVip = "community.vip";
    public const string DiscordRead = "discord.read";
    public const string DiscordWrite = "discord.write";
    public const string SessionsWrite = "sessions.write";
    public const string AnalyticsRead = "analytics.read";
    public const string IntegrationsManage = "integrations.manage";
    public const string TeamManage = "team.manage";
    public const string WorkspaceDelete = "workspace.delete";

    public static readonly IReadOnlyList<string> All =
    [
        StreamsRead, StreamsWrite, ClipsRead, ClipsWrite, CommunityRead, CommunityWrite, CommunityBan, CommunityVip,
        DiscordRead, DiscordWrite, SessionsWrite, AnalyticsRead, IntegrationsManage, TeamManage, WorkspaceDelete,
    ];
}

/// <summary>
/// Role → permission mapping from architecture.md §6 (decision D3), in one place. Moderators only get the areas granted
/// to them, may ban with a reason but not give VIP, and never manage integrations, the team, streams or the workspace.
/// </summary>
public static class RolePermissions
{
    private static readonly Dictionary<string, string[]> ModeratorAreas = new()
    {
        ["clips"] = [Permissions.ClipsRead, Permissions.ClipsWrite],
        ["community"] = [Permissions.CommunityRead, Permissions.CommunityWrite, Permissions.CommunityBan],
        ["discord"] = [Permissions.DiscordRead, Permissions.DiscordWrite],
        ["sessions"] = [Permissions.SessionsWrite],
        ["analytics"] = [Permissions.AnalyticsRead],
    };

    public static IReadOnlyCollection<string> For(string teamRole, IEnumerable<string> moderatorAreas) => teamRole switch
    {
        "owner" => Permissions.All,
        "co_owner" => [.. Permissions.All.Where(p => p != Permissions.WorkspaceDelete)],
        "moderator" => [.. moderatorAreas.Where(ModeratorAreas.ContainsKey).SelectMany(a => ModeratorAreas[a]).Distinct()],
        _ => [],
    };
}
