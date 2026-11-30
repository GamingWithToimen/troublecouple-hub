namespace TroubleCouple.Domain.Community;

/// <summary>The derived display role (database.md §3.5) and the role filter values; never stored.</summary>
public static class MemberRoles
{
    public const string All = "all";
    public const string Mod = "mod";
    public const string Vip = "vip";
    public const string Sub = "sub";
    public const string Follower = "follower";
    public const string Banned = "banned";

    /// <summary>A Discord-only member: not linked and not known on Twitch.</summary>
    public const string Discord = "discord";

    /// <summary>On Twitch (chatted, was in the chatter list, was held by AutoMod) but does not follow; listed under All only.</summary>
    public const string Viewer = "viewer";

    /// <summary>The role filter segments, in prototype order.</summary>
    public static readonly IReadOnlyList<string> Filters = [All, Mod, Vip, Sub, Follower, Banned];
}

/// <summary>How a Twitch and a Discord identity were linked (decision D7: v1 only links by hand).</summary>
public static class LinkSources
{
    public const string Manual = "manual";
    public const string DiscordConnection = "discord_connection";
    public const string NameMatch = "name_match";

    public static readonly IReadOnlyList<string> All = [Manual, DiscordConnection, NameMatch];
}

public static class ActivityTypes
{
    public const string Follow = "follow";
    public const string Subscribe = "subscribe";
    public const string Resubscribe = "resubscribe";
    public const string GiftSubs = "gift_subs";
    public const string Raid = "raid";
    public const string DiscordJoin = "discord_join";

    public static readonly IReadOnlyList<string> All = [Follow, Subscribe, Resubscribe, GiftSubs, Raid, DiscordJoin];
}

public static class ModerationActions
{
    public const string Timeout = "timeout";
    public const string Ban = "ban";
    public const string Unban = "unban";
    public const string VipAdd = "vip_add";
    public const string VipRemove = "vip_remove";
    public const string MessageDeny = "message_deny";

    public static readonly IReadOnlyList<string> All = [Timeout, Ban, Unban, VipAdd, VipRemove, MessageDeny];
}

public static class ModerationPlatforms
{
    public const string Twitch = "twitch";
    public const string Discord = "discord";

    public static readonly IReadOnlyList<string> All = [Twitch, Discord];
}

public static class ModerationResults
{
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";

    public static readonly IReadOnlyList<string> All = [Succeeded, Failed];
}

public static class QueueStatuses
{
    public const string Pending = "pending";
    public const string Allowed = "allowed";
    public const string Denied = "denied";
    public const string Expired = "expired";

    public static readonly IReadOnlyList<string> All = [Pending, Allowed, Denied, Expired];
}

public static class CommunityEventTypes
{
    public const string DiscordEvent = "discord_event";
    public const string StreamEvent = "stream_event";
    public const string GamingSession = "gaming_session";

    public static readonly IReadOnlyList<string> All = [DiscordEvent, StreamEvent, GamingSession];
}
