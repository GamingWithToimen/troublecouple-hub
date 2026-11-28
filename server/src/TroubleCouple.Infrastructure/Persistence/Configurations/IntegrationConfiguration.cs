using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class IntegrationConfiguration : IEntityTypeConfiguration<Integration>
{
    public void Configure(EntityTypeBuilder<Integration> builder)
    {
        builder.ToTable("integrations", t =>
        {
            t.HasCheckConstraint("ck_integrations_provider", UserPreferencesConfiguration.In("provider", Providers.All));
            t.HasCheckConstraint("ck_integrations_state", UserPreferencesConfiguration.In("state", IntegrationStates.All));
        });
        builder.HasKey(i => i.Provider);
        builder.Property(i => i.Provider).HasMaxLength(32);
        builder.Property(i => i.State).HasMaxLength(16);
        builder.Property(i => i.Scopes).HasColumnType("text[]");
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.ConnectedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Action).HasMaxLength(64);
        builder.Property(a => a.EntityType).HasMaxLength(64);
        builder.Property(a => a.EntityId).HasMaxLength(128);
        builder.Property(a => a.DetailsJson).HasColumnName("details").HasColumnType("jsonb");
        builder.HasIndex(a => a.OccurredAt).IsDescending();
        // Keep the history when a user is removed (append-only, architecture.md §8).
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.SetNull);
    }
}
