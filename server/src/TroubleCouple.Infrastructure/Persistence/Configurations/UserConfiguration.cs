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

        // Enums are text with a check constraint: readable in SQL, safe to extend (database.md §1).
        var allowed = string.Join(", ", TeamRoles.All.Select(r => $"'{r}'"));
        builder.ToTable(t => t.HasCheckConstraint("ck_users_team_role", $"team_role IN ({allowed})"));
    }
}
