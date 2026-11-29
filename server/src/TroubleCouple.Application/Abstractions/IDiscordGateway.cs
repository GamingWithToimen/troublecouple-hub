namespace TroubleCouple.Application.Abstractions;

/// <summary>TC Bot's live connection (state "online", "connecting" or "offline").</summary>
public sealed record DiscordBotStatus(string State, string? Username, string Version, DateTimeOffset? ConnectedSince, int? LatencyMs);

/// <summary>What the gateway tells the hub. Message text is only ever held in memory (D17).</summary>
public abstract record DiscordGatewayEvent(DateTimeOffset At);

public sealed record MessageSeen(
    string ChannelId, string MessageId, string AuthorId, string AuthorName, bool IsBot, IReadOnlyList<string> AuthorRoleIds, string? Content, DateTimeOffset At)
    : DiscordGatewayEvent(At);

public sealed record MemberJoined(string UserId, string Name, DateTimeOffset At) : DiscordGatewayEvent(At);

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

    Task StartAsync(string botToken, CancellationToken cancellationToken);

    Task StopAsync(CancellationToken cancellationToken);
}

/// <summary>"Restart bot": disposes and reconnects the gateway client.</summary>
public interface IDiscordBotControl
{
    Task RestartAsync(CancellationToken cancellationToken);
}
