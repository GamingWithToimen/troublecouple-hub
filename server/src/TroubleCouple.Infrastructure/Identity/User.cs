using Microsoft.AspNetCore.Identity;
using TroubleCouple.Domain.Common;

namespace TroubleCouple.Infrastructure.Identity;

/// <summary>
/// A hub user. External logins only: password columns stay null (ADR-004). Under D2c the two owners share one user,
/// the troublecouple Twitch account. The avatar is always the Twitch picture (D26).
/// </summary>
public sealed class User : IdentityUser<Guid>, IAuditable
{
    public const int DisplayNameMaxLength = 25;
    public const int BioMaxLength = 300;
    public const int PronounsMaxLength = 20;

    public User() => Id = Guid.CreateVersion7();

    public string DisplayName { get; set; } = string.Empty;

    /// <summary><c>owner</c>, <c>co_owner</c> or <c>moderator</c>; mirrored to Identity roles for policies.</summary>
    public string TeamRole { get; set; } = TeamRoles.Owner;

    public string Bio { get; set; } = string.Empty;

    /// <summary><c>en</c> now; <c>nl</c> once the Dutch translation ships (D19).</summary>
    public string Language { get; set; } = "en";

    public string TimeZone { get; set; } = "Europe/Amsterdam";

    public string? Pronouns { get; set; }

    public string? TwitchLogin { get; set; }

    public string? TwitchAvatarUrl { get; set; }

    public DateTimeOffset? LastSignInAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

public sealed class Role : IdentityRole<Guid>
{
    public Role() => Id = Guid.CreateVersion7();
}

public static class TeamRoles
{
    public const string Owner = "owner";
    public const string CoOwner = "co_owner";
    public const string Moderator = "moderator";

    public static readonly IReadOnlyList<string> All = [Owner, CoOwner, Moderator];
}
