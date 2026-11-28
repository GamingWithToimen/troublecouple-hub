using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.Property(u => u.DisplayName).HasMaxLength(User.DisplayNameMaxLength).IsRequired();
        builder.Property(u => u.TeamRole).HasMaxLength(16).IsRequired();
        builder.Property(u => u.Bio).HasMaxLength(User.BioMaxLength).IsRequired().HasDefaultValue(string.Empty);
        builder.Property(u => u.Language).HasMaxLength(5).IsRequired().HasDefaultValue("en");
        builder.Property(u => u.TimeZone).HasMaxLength(64).IsRequired().HasDefaultValue("Europe/Amsterdam");
        builder.Property(u => u.Pronouns).HasMaxLength(User.PronounsMaxLength);
        builder.Property(u => u.TwitchLogin).HasMaxLength(25);

        // Enums are text with a check constraint: readable in SQL, safe to extend (database.md §1).
        var roles = string.Join(", ", TeamRoles.All.Select(r => $"'{r}'"));
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("ck_users_team_role", $"team_role IN ({roles})");
            t.HasCheckConstraint("ck_users_language", "language IN ('en', 'nl')");
        });
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder) =>
        builder.HasData(
            Seed("019ac9a0-0000-7000-8000-0000000000a1", TeamRoles.Owner),
            Seed("019ac9a0-0000-7000-8000-0000000000a2", TeamRoles.CoOwner),
            Seed("019ac9a0-0000-7000-8000-0000000000a3", TeamRoles.Moderator));

    private static Role Seed(string id, string name) =>
        new() { Id = Guid.Parse(id), Name = name, NormalizedName = name.ToUpperInvariant(), ConcurrencyStamp = id };
}
