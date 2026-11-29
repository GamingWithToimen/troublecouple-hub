namespace TroubleCouple.Application.Auth;

/// <summary>Bound from <c>Bootstrap</c>: the only Twitch user allowed to sign in under decision D2c.</summary>
public sealed class BootstrapOptions
{
    public const string SectionName = "Bootstrap";

    public string? OwnerTwitchUserId { get; set; }
}

/// <summary>Broadcaster scopes requested at sign-in (integrations.md §1.2, D24), plus channel:manage:videos for D6 and clips:edit for D29 and channel:manage:clips for D30.</summary>
public static class TwitchScopes
{
    public static readonly IReadOnlyList<string> Broadcaster =
    [
        "channel:read:subscriptions",
        "moderator:read:followers",
        "moderator:read:chatters",
        "channel:manage:schedule",
        "channel:manage:videos",
        "clips:edit",
        "channel:manage:clips",
        "moderator:manage:automod",
        "moderator:manage:banned_users",
        "channel:manage:vips",
        "moderation:read",
        "user:read:chat",
    ];
}

/// <summary>What Twitch told us about the person who just signed in, and the tokens it issued.</summary>
public sealed record TwitchLogin(
    string TwitchUserId,
    string Login,
    string DisplayName,
    string? AvatarUrl,
    string AccessToken,
    string? RefreshToken,
    DateTimeOffset? ExpiresAt,
    IReadOnlyList<string> Scopes);

public enum SignInOutcome
{
    SignedIn,
    FirstSignIn,
    Refused,
}

public sealed record SignInResult(SignInOutcome Outcome, Guid? UserId);

public sealed record HubUser(Guid Id, string DisplayName, string? TwitchLogin, string? AvatarUrl, string TeamRole);

/// <summary>User accounts, implemented with ASP.NET Core Identity in Infrastructure.</summary>
public interface IHubUsers
{
    Task<IReadOnlyList<HubUser>> ListAsync(CancellationToken cancellationToken);

    Task<Me.ProfileDto?> GetProfileAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Stores an already validated profile.</summary>
    Task UpdateProfileAsync(Guid userId, Me.UpdateProfileRequest profile, CancellationToken cancellationToken);

    Task<HubUser?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<HubUser?> FindByTwitchIdAsync(string twitchUserId, CancellationToken cancellationToken);

    /// <summary>Creates the owner account with its Twitch login, role, default preferences and notification matrix.</summary>
    Task<HubUser> CreateOwnerAsync(TwitchLogin login, CancellationToken cancellationToken);

    /// <summary>Refreshes what Twitch owns (login, avatar) and stamps the sign-in time. The display name stays the user's.</summary>
    Task RecordSignInAsync(Guid userId, TwitchLogin login, DateTimeOffset now, CancellationToken cancellationToken);
}
