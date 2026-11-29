using TroubleCouple.Domain.Common;

namespace TroubleCouple.Domain.Integrations;

public static class Providers
{
    public const string Twitch = "twitch";
    public const string Discord = "discord";
    public const string YouTube = "youtube";
    public const string StreamElements = "streamelements";

    /// <summary>Kick is display-only ("Unavailable") and has no row (database.md §3.2).</summary>
    public static readonly IReadOnlyList<string> All = [Twitch, Discord, YouTube, StreamElements];
}

public static class IntegrationStates
{
    public const string Connected = "connected";
    public const string Disconnected = "disconnected";
    public const string Error = "error";

    public static readonly IReadOnlyList<string> All = [Connected, Disconnected, Error];
}

/// <summary>A workspace connection to a platform. Tokens are stored only in protected (encrypted) form.</summary>
public sealed class Integration : IAuditable
{
    private Integration(string provider) => Provider = provider;

    public string Provider { get; private set; }

    public string State { get; private set; } = IntegrationStates.Disconnected;

    public string? ExternalAccountId { get; private set; }

    public string? ExternalAccountName { get; private set; }

    public List<string> Scopes { get; private set; } = [];

    public string? AccessTokenProtected { get; private set; }

    public string? RefreshTokenProtected { get; private set; }

    public DateTimeOffset? TokenExpiresAt { get; private set; }

    public Guid? ConnectedByUserId { get; private set; }

    public DateTimeOffset? ConnectedAt { get; private set; }

    public DateTimeOffset? LastSyncAt { get; private set; }

    public string? LastErrorCode { get; private set; }

    public string? LastErrorMessage { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public static Integration Create(string provider) => new(AllowedValues.OneOf(provider, Providers.All, nameof(provider)));

    public void Connect(
        string externalAccountId, string externalAccountName, IEnumerable<string> scopes,
        string accessTokenProtected, string? refreshTokenProtected, DateTimeOffset? tokenExpiresAt,
        Guid connectedByUserId, DateTimeOffset now)
    {
        State = IntegrationStates.Connected;
        ExternalAccountId = externalAccountId;
        ExternalAccountName = externalAccountName;
        Scopes = [.. scopes];
        AccessTokenProtected = accessTokenProtected;
        RefreshTokenProtected = refreshTokenProtected;
        TokenExpiresAt = tokenExpiresAt;
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        LastErrorCode = null;
        LastErrorMessage = null;
    }

    /// <summary>
    /// Discord: the server TC Bot joined. The bot token lives in server configuration, so no user token is stored here.
    /// </summary>
    public void ConnectServer(string guildId, string guildName, Guid connectedByUserId, DateTimeOffset now)
    {
        State = IntegrationStates.Connected;
        ExternalAccountId = guildId;
        ExternalAccountName = guildName;
        Scopes = ["bot", "applications.commands"];
        ConnectedByUserId = connectedByUserId;
        ConnectedAt = now;
        LastSyncAt = now;
        LastErrorCode = null;
        LastErrorMessage = null;
    }

    /// <summary>New tokens from a refresh; a working token also ends an error state.</summary>
    public void ReplaceTokens(string accessTokenProtected, string? refreshTokenProtected, DateTimeOffset? tokenExpiresAt)
    {
        AccessTokenProtected = accessTokenProtected;
        RefreshTokenProtected = refreshTokenProtected ?? RefreshTokenProtected;
        TokenExpiresAt = tokenExpiresAt;
        State = IntegrationStates.Connected;
        LastErrorCode = null;
        LastErrorMessage = null;
    }

    /// <summary>The provider refused the token: the card turns amber with this reason (integrations.md §5).</summary>
    public void MarkError(string code, string message)
    {
        State = IntegrationStates.Error;
        LastErrorCode = code;
        LastErrorMessage = message;
    }

    public void MarkSynced(DateTimeOffset now) => LastSyncAt = now;

    /// <summary>The provider answered again (Discord refresh): an error state ends, a disconnect stays.</summary>
    public void MarkReachable(DateTimeOffset now)
    {
        LastSyncAt = now;
        if (State == IntegrationStates.Error)
        {
            State = IntegrationStates.Connected;
            LastErrorCode = null;
            LastErrorMessage = null;
        }
    }

    /// <summary>
    /// Decision D16: the hub shows "Not connected" at once, but the token is revoked only after the Undo window,
    /// so it stays stored until <see cref="ClearTokens"/>.
    /// </summary>
    public void Disconnect() => State = IntegrationStates.Disconnected;

    public void Restore()
    {
        if (AccessTokenProtected is null)
        {
            throw new InvalidOperationException("The token was already revoked; connect again instead.");
        }

        State = IntegrationStates.Connected;
    }

    public void ClearTokens()
    {
        AccessTokenProtected = null;
        RefreshTokenProtected = null;
        TokenExpiresAt = null;
    }
}
