namespace TroubleCouple.Application.Abstractions;

/// <summary>TC Bot's live connection (state "online", "connecting" or "offline").</summary>
public sealed record DiscordBotStatus(string State, string? Username, string Version, DateTimeOffset? ConnectedSince, int? LatencyMs);

/// <summary>What the gateway tells the hub. Message text is only ever held in memory (D17).</summary>
public abstract record DiscordGatewayEvent(DateTimeOffset At)
{
    /// <summary>The server the event came from; events from any other server are ignored.</summary>
    public string? GuildId { get; init; }
}

public sealed record MessageSeen(
    string ChannelId, string MessageId, string AuthorId, string AuthorName, bool IsBot, IReadOnlyList<string> AuthorRoleIds, string? Content, DateTimeOffset At)
    : DiscordGatewayEvent(At)
{
    /// <summary>The owner, admins and anyone who may manage messages: never caught by the caps filter.</summary>
    public bool AuthorCanModerate { get; init; }
}

public sealed record MemberJoined(string UserId, string Name, DateTimeOffset At) : DiscordGatewayEvent(At)
{
    /// <summary>The account's username, the value the member sync stores; <see cref="Name"/> is the display name.</summary>
    public string? Username { get; init; }
}

/// <summary>
/// A message button was clicked (INTERACTION_CREATE). Answered over REST with <see cref="IDiscordApi.RespondToInteractionAsync"/>
/// within 3 seconds; the gateway never acknowledges it by itself.
/// </summary>
public sealed record ButtonPressed(
    string InteractionId, string Token, string CustomId, string UserId, string Username, IReadOnlyList<string> RoleIds, DateTimeOffset At) : DiscordGatewayEvent(At);

public sealed record MemberLeft(string UserId, DateTimeOffset At) : DiscordGatewayEvent(At);

public sealed record VoiceCountChanged(string ChannelId, int Count, DateTimeOffset At) : DiscordGatewayEvent(At);

public sealed record AutoModBlocked(DateTimeOffset At) : DiscordGatewayEvent(At);

/// <summary>The Discord gateway client (Discord.Net in production, a fake in tests).</summary>
public interface IDiscordGateway
{
    DiscordBotStatus Status { get; }

    /// <summary>Members per role from the member cache; used when Discord's REST count is not available.</summary>
    IReadOnlyDictionary<string, int>? RoleMemberCounts { get; }

    event Func<DiscordGatewayEvent, Task>? Received;

    /// <summary>Whether TC Bot may read a channel's message history; null when the gateway does not know (not connected yet).</summary>
    bool? CanReadHistory(string channelId);

    /// <summary>Connects for the one server the hub is connected to; events from other servers carry their own guild id.</summary>
    Task StartAsync(string botToken, string guildId, CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);
}

/// <summary>"Restart bot": disposes and reconnects the gateway client.</summary>
public interface IDiscordBotControl
{
    Task RestartAsync(CancellationToken cancellationToken);
}
