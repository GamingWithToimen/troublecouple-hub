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
}
