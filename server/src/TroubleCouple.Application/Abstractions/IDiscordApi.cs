using TroubleCouple.Domain.Discord;

namespace TroubleCouple.Application.Abstractions;

public sealed record DiscordGuildInfo(
    string Id, string Name, string? IconUrl, int PremiumTier, int PremiumSubscriptionCount, int MemberCount, int PresenceCount, DateTimeOffset CreatedAt);

/// <summary>Type uses the hub's names (<see cref="DiscordChannelTypes"/>); threads, forums and DMs are left out.</summary>
public sealed record DiscordChannelInfo(string Id, string Name, string Type, string? ParentId, int Position);

public sealed record DiscordRoleInfo(string Id, string Name, int Color, int Position, bool Managed, bool Hoist = false, bool Mentionable = false);

/// <summary>A role as the hub creates or edits it; new roles never get permissions.</summary>
public sealed record DiscordRoleChange(string Name, int Color, bool Hoist, bool Mentionable);

/// <summary>A server member; <paramref name="DisplayName"/> is the nickname, else the global name, else the username.</summary>
public sealed record DiscordMemberInfo(string UserId, string Username, string DisplayName, DateTimeOffset? JoinedAt, bool IsBot);

/// <summary>A server listed for the user in the connect flow (OAuth <c>guilds</c> scope).</summary>
public sealed record DiscordUserGuild(string Id, string Name, string? IconUrl, bool Owner, long Permissions);

/// <summary>An OAuth code exchanged for a user token; <see cref="GuildId"/> is set when the bot was just installed.</summary>
public sealed record DiscordUserToken(string AccessToken, string? GuildId);

public sealed record DiscordEmbed(string? Title, string? Description, string? Url, string? ImageUrl, int? Color = 0x5865F2);

public sealed record DiscordAttachment(string FileName, Func<Stream> Open);

/// <param name="Nonce">At most 25 characters; with it Discord refuses a second post of the same message (a retry after a lost answer).</param>
/// <summary>
/// A bot message. <paramref name="Buttons"/> null leaves components alone on an edit; an empty list removes them.
/// <paramref name="ReplyToMessageId"/> makes it a reply (the session reminder).
/// </summary>
public sealed record DiscordOutgoingMessage(
    string Content, DiscordEmbed? Embed, DiscordMention Mention, DiscordAttachment? File = null, string? Nonce = null,
    IReadOnlyList<DiscordButton>? Buttons = null, string? ReplyToMessageId = null);

/// <summary>A message button: primary (blurple) or secondary (grey), answered through the gateway's INTERACTION_CREATE.</summary>
public sealed record DiscordButton(string CustomId, string Label, bool Primary);

/// <summary>An AutoMod rule as the hub creates it (integrations.md §2.4).</summary>
public sealed record DiscordAutoModRule(
    string Name, int TriggerType, IReadOnlyList<int> Presets, IReadOnlyList<string> RegexPatterns, IReadOnlyList<string> ExemptRoleIds, string? AlertChannelId);

/// <summary>Discord REST (bot token unless stated). Only what the hub uses, hand-written so tests can stub it (ADR-013).</summary>
public interface IDiscordApi
{
    bool IsConfigured { get; }

    Task<DiscordGuildInfo> GetGuildAsync(string guildId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DiscordChannelInfo>> GetChannelsAsync(string guildId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DiscordRoleInfo>> GetRolesAsync(string guildId, CancellationToken cancellationToken);

    /// <summary>Members per role id; null when Discord does not offer the count (the gateway cache is used then).</summary>
    Task<IReadOnlyDictionary<string, int>?> GetRoleMemberCountsAsync(string guildId, CancellationToken cancellationToken);

    /// <summary>When each message in a channel after <paramref name="after"/> was sent (history; needs Read Message History).</summary>
    Task<IReadOnlyList<DateTimeOffset>> GetMessageTimesAsync(string channelId, DateTimeOffset after, CancellationToken cancellationToken);

    /// <summary>All members, page by page; bots are left out.</summary>
    Task<IReadOnlyList<DiscordMemberInfo>> GetMembersAsync(string guildId, CancellationToken cancellationToken);

    /// <summary>Times a member out until <paramref name="until"/>; null lifts the timeout.</summary>
    Task TimeoutMemberAsync(string guildId, string userId, DateTimeOffset? until, CancellationToken cancellationToken);

    Task BanMemberAsync(string guildId, string userId, string? reason, CancellationToken cancellationToken);

    Task UnbanMemberAsync(string guildId, string userId, CancellationToken cancellationToken);

    /// <summary>Creates a role without permissions (<c>permissions: "0"</c>).</summary>
    Task<DiscordRoleInfo> CreateRoleAsync(string guildId, DiscordRoleChange role, CancellationToken cancellationToken);

    /// <summary>Changes name, color, hoist and mentionable; never permissions.</summary>
    Task<DiscordRoleInfo> EditRoleAsync(string guildId, string roleId, DiscordRoleChange role, CancellationToken cancellationToken);

    Task DeleteRoleAsync(string guildId, string roleId, CancellationToken cancellationToken);

    /// <summary>The role ids TC Bot itself has on the server.</summary>
    Task<IReadOnlyList<string>> GetBotRoleIdsAsync(string guildId, CancellationToken cancellationToken);

    Task AddMemberRoleAsync(string guildId, string userId, string roleId, CancellationToken cancellationToken);

    Task RemoveMemberRoleAsync(string guildId, string userId, string roleId, CancellationToken cancellationToken);

    /// <summary>An external scheduled event (entity type 3) with a location; returns its id.</summary>
    Task<string> CreateScheduledEventAsync(string guildId, string name, DateTimeOffset start, DateTimeOffset end, string location, CancellationToken cancellationToken);

    Task<string> PostMessageAsync(string channelId, DiscordOutgoingMessage message, CancellationToken cancellationToken);

    Task EditMessageAsync(string channelId, string messageId, DiscordOutgoingMessage message, CancellationToken cancellationToken);

    Task DeleteMessageAsync(string channelId, string messageId, CancellationToken cancellationToken);

    /// <summary>Answers a button click within Discord's 3 seconds: an ephemeral message only the clicker sees, pinging nobody.</summary>
    Task RespondToInteractionAsync(string interactionId, string token, string text, CancellationToken cancellationToken);

    /// <summary>Opens a DM channel and posts to it. Closed DMs (403, code 50007) throw <see cref="DiscordApiException"/>.</summary>
    Task SendDirectMessageAsync(string userId, string text, CancellationToken cancellationToken);

    Task LeaveGuildAsync(string guildId, CancellationToken cancellationToken);

    Task<string> SaveAutoModRuleAsync(string guildId, string? ruleId, DiscordAutoModRule rule, CancellationToken cancellationToken);

    Task DeleteAutoModRuleAsync(string guildId, string ruleId, CancellationToken cancellationToken);

    Task SetSlowModeAsync(string channelId, int seconds, CancellationToken cancellationToken);

    Task SetVerificationLevelAsync(string guildId, int level, CancellationToken cancellationToken);

    Task PauseInvitesAsync(string guildId, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>OAuth: exchange a code from the connect flow (client credentials, not the bot token).</summary>
    Task<DiscordUserToken> ExchangeCodeAsync(string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<DiscordUserGuild>> GetUserGuildsAsync(string userAccessToken, CancellationToken cancellationToken);

    /// <summary>OAuth: ends the user's short-lived token once the connect flow no longer needs it (best effort).</summary>
    Task RevokeUserTokenAsync(string userAccessToken, CancellationToken cancellationToken);
}

/// <summary>Discord said 401/403 to the bot, or the app keys are missing.</summary>
public sealed class DiscordNotConnectedException(string message) : Exception(message);

/// <summary>Discord asked us to wait (429); the outbox tries again after <see cref="RetryAfter"/> without counting an attempt.</summary>
public sealed class DiscordRateLimitedException(TimeSpan retryAfter) : Exception($"Discord asked to wait {retryAfter.TotalSeconds:0.#} s")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public sealed class DiscordApiException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;

    public bool IsTransient => Status is 0 or 408 or >= 500;
}
