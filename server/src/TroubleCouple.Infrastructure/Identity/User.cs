using Microsoft.AspNetCore.Identity;
using TroubleCouple.Domain.Common;

namespace TroubleCouple.Infrastructure.Identity;

/// <summary>
/// A hub user. External logins only: password columns stay null (ADR-004).
/// Profile and preference columns from database.md §3.1 arrive with Phase 3.
/// </summary>
public sealed class User : IdentityUser<Guid>, IAuditable
{
    public const int DisplayNameMaxLength = 25;

    public User() => Id = Guid.CreateVersion7();

    public string DisplayName { get; set; } = string.Empty;

    /// <summary><c>owner</c>, <c>co_owner</c> or <c>moderator</c>; mirrored to Identity roles for policies.</summary>
    public string TeamRole { get; set; } = TeamRoles.Owner;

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
