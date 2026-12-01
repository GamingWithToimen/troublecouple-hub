using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Community;

/// <summary>
/// A person in the community (not a hub user), keyed per platform: a Twitch row by <see cref="TwitchUserId"/>, a Discord-only row
/// by <see cref="DiscordUserId"/>. Linking (D7) merges a Discord-only row into a Twitch row. Chat text is never stored (D17).
/// </summary>
public sealed class CommunityMember : Entity, IAuditable
{
    private CommunityMember()
    {
    }

    public string? TwitchUserId { get; private set; }

    public string? TwitchLogin { get; private set; }

    public string? TwitchDisplayName { get; private set; }

    public string? DiscordUserId { get; private set; }

    public string? DiscordUsername { get; private set; }

    public string? LinkSource { get; private set; }

    public DateTimeOffset? FollowedAt { get; private set; }

    public bool IsSubscriber { get; private set; }

    public string? SubTier { get; private set; }

    public int SubMonths { get; private set; }

    public bool IsVip { get; private set; }

    public bool IsModerator { get; private set; }

    public bool IsBanned { get; private set; }

    public DateTimeOffset? BannedAt { get; private set; }

    public DateTimeOffset? JoinedDiscordAt { get; private set; }

    /// <summary>Set when a Discord-only member is no longer in the server; such members are hidden from the lists.</summary>
    public DateTimeOffset? LeftDiscordAt { get; private set; }

    public int ChatMessageCount { get; private set; }

    /// <summary>When the member first chatted (the "new this month" chatters KPI).</summary>
    public DateTimeOffset? FirstChatAt { get; private set; }

    /// <summary>The last chat message (the "Active chatters (30d)" KPI); presence alone does not count.</summary>
    public DateTimeOffset? LastChatAt { get; private set; }

    /// <summary>Decision D7b: +5 minutes per chatter-list sample while live.</summary>
    public int WatchMinutesEstimate { get; private set; }

    public DateTimeOffset LastSeenAt { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public bool IsLinked => TwitchUserId is not null && DiscordUserId is not null;

    public string Name => TwitchDisplayName ?? TwitchLogin ?? DiscordUsername ?? string.Empty;

    /// <summary>
    /// Banned overrides everything, then Moderator > VIP > Subscriber > Follower; a Discord-only member shows Discord and
    /// a Twitch member who does not follow (a lurker from the chatter list) shows Viewer.
    /// </summary>
    public string DisplayRole =>
        IsBanned ? MemberRoles.Banned
        : IsModerator ? MemberRoles.Mod
        : IsVip ? MemberRoles.Vip
        : IsSubscriber ? MemberRoles.Sub
        : TwitchUserId is null ? MemberRoles.Discord
        : FollowedAt is null ? MemberRoles.Viewer
        : MemberRoles.Follower;

    public static CommunityMember FromTwitch(string twitchUserId, string login, string displayName, DateTimeOffset now)
    {
        var m = new CommunityMember { TwitchUserId = twitchUserId, LastSeenAt = now };
        m.ApplyTwitch(login, displayName);
        return m;
    }

    public static CommunityMember FromDiscord(string discordUserId, string username, DateTimeOffset? joinedAt, DateTimeOffset now) =>
        new() { DiscordUserId = discordUserId, DiscordUsername = username, JoinedDiscordAt = joinedAt, LastSeenAt = joinedAt ?? now };

    /// <summary>Twitch logins can change; the row stays keyed on the user id (Review Focus 3).</summary>
    public void ApplyTwitch(string login, string displayName)
    {
        TwitchLogin = login.ToLowerInvariant();
        TwitchDisplayName = string.IsNullOrWhiteSpace(displayName) ? login : displayName;
    }

    public void ApplyDiscord(string username, DateTimeOffset? joinedAt)
    {
        DiscordUsername = username;
        JoinedDiscordAt = joinedAt ?? JoinedDiscordAt;
        LeftDiscordAt = null;
    }

    /// <summary>
    /// No longer in the server: a Discord-only member is hidden (kept for notes and history); a linked member only loses
    /// the Discord half.
    /// </summary>
    public void LeaveDiscord(DateTimeOffset now)
    {
        if (TwitchUserId is null)
        {
            LeftDiscordAt ??= now;
            return;
        }

        DiscordUserId = null;
        DiscordUsername = null;
        JoinedDiscordAt = null;
        LinkSource = null;
    }

    public void SetFollowed(DateTimeOffset? at) => FollowedAt = at;

    public void SetSubscription(bool isSubscriber, string? tier, int months)
    {
        IsSubscriber = isSubscriber;
        SubTier = isSubscriber ? tier : null;
        SubMonths = isSubscriber ? Math.Max(SubMonths, Math.Max(0, months)) : 0;
    }

    public void SetVip(bool value) => IsVip = value;

    public void SetModerator(bool value) => IsModerator = value;

    public void SetBanned(bool value, DateTimeOffset? at)
    {
        IsBanned = value;
        BannedAt = value ? at ?? BannedAt : null;
    }

    public void RecordChat(int messages, DateTimeOffset at)
    {
        if (messages <= 0)
        {
            return;
        }

        ChatMessageCount += messages;
        FirstChatAt ??= at;
        if (LastChatAt is null || at > LastChatAt)
        {
            LastChatAt = at;
        }

        Seen(at);
    }

    public void AddWatchMinutes(int minutes) => WatchMinutesEstimate += Math.Max(0, minutes);

    public void Seen(DateTimeOffset at)
    {
        if (at > LastSeenAt)
        {
            LastSeenAt = at;
        }
    }

    /// <summary>Copies the Discord fields of a Discord-only row; the caller deletes that row.</summary>
    public void LinkDiscord(CommunityMember discordOnly, string source)
    {
        if (TwitchUserId is null || DiscordUserId is not null)
        {
            throw new InvalidOperationException("Only a Twitch member without Discord can be linked.");
        }

        if (discordOnly.TwitchUserId is not null || discordOnly.DiscordUserId is null)
        {
            throw new InvalidOperationException("Only a Discord-only member can be linked to.");
        }

        DiscordUserId = discordOnly.DiscordUserId;
        DiscordUsername = discordOnly.DiscordUsername;
        JoinedDiscordAt = discordOnly.JoinedDiscordAt;
        LinkSource = AllowedValues.OneOf(source, LinkSources.All, nameof(source));
        Seen(discordOnly.LastSeenAt);
    }

    /// <summary>Splits the Discord half off again as a new Discord-only row.</summary>
    public CommunityMember UnlinkDiscord(DateTimeOffset now)
    {
        if (!IsLinked)
        {
            throw new InvalidOperationException("This member is not linked.");
        }

        var discord = FromDiscord(DiscordUserId!, DiscordUsername ?? string.Empty, JoinedDiscordAt, now);
        DiscordUserId = null;
        DiscordUsername = null;
        JoinedDiscordAt = null;
        LinkSource = null;
        return discord;
    }
}
