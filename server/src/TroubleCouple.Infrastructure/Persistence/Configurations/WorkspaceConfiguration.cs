using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Workspaces;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    /// <summary>Fixed id of the single workspace row seeded by the first migration.</summary>
    public static readonly Guid SeedId = Guid.Parse("019ac9a0-0000-7000-8000-000000000001");

    public void Configure(EntityTypeBuilder<Workspace> builder)
    {
        builder.ToTable("workspace");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Name).HasMaxLength(Workspace.NameMaxLength).IsRequired();
        builder.Property(w => w.TimeZone).HasMaxLength(64).IsRequired();
        builder.Property(w => w.TwitchChannelLogin).HasMaxLength(25).IsRequired();

        builder.HasData(new
        {
            Id = SeedId,
            Name = "TroubleCouple",
            TimeZone = "Europe/Amsterdam",
            TwitchChannelLogin = "troublecouple",
            CreatedAt = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero),
            UpdatedAt = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero),
        });
    }
}
