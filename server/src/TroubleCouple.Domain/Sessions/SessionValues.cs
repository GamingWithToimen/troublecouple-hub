namespace TroubleCouple.Domain.Sessions;

/// <summary>Stored session status; open / soon / full are computed (<see cref="SessionShownStatuses"/>).</summary>
public static class SessionStatuses
{
    public const string Scheduled = "scheduled";
    public const string Cancelled = "cancelled";
    public const string Completed = "completed";

    public static readonly IReadOnlyList<string> All = [Scheduled, Cancelled, Completed];
}

/// <summary>Prototype sStat: Full, Starting soon (within 12 hours), Open.</summary>
public static class SessionShownStatuses
{
    public const string Open = "open";
    public const string Soon = "soon";
    public const string Full = "full";
}

public static class SessionPlatforms
{
    public const string Pc = "pc";
    public const string CrossPlay = "cross_play";
    public const string PlayStation = "playstation";
    public const string Xbox = "xbox";
    public const string Switch = "switch";
    public const string Browser = "browser";

    public static readonly IReadOnlyList<string> All = [Pc, CrossPlay, PlayStation, Xbox, Switch, Browser];

    public static string Label(string platform) => platform switch
    {
        Pc => "PC",
        CrossPlay => "Cross-play",
        PlayStation => "PlayStation",
        Xbox => "Xbox",
        Switch => "Switch",
        _ => "Browser",
    };
}

/// <summary>"Who can join" (D15).</summary>
public static class SessionAudiences
{
    public const string Everyone = "everyone";
    public const string DiscordMembers = "discord_members";
    public const string Subscribers = "subscribers";
    public const string VipsAndMods = "vips_and_mods";

    public static readonly IReadOnlyList<string> All = [Everyone, DiscordMembers, Subscribers, VipsAndMods];
}

public static class ParticipantStatuses
{
    public const string Joined = "joined";
    public const string Waitlisted = "waitlisted";

    public static readonly IReadOnlyList<string> All = [Joined, Waitlisted];
}

public static class ParticipantSources
{
    public const string Hub = "hub";
    public const string Discord = "discord";

    public static readonly IReadOnlyList<string> All = [Hub, Discord];
}

public sealed record JoinResult(string Status, int? Position, bool Changed);

public sealed record LeaveResult(bool Changed, SessionParticipant? Promoted);
