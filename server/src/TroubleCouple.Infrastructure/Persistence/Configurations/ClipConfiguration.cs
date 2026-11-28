using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Streams;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class ClipConfiguration : IEntityTypeConfiguration<Clip>
{
    public void Configure(EntityTypeBuilder<Clip> builder)
    {
        builder.ToTable("clips", t =>
        {
            t.HasCheckConstraint("ck_clips_kind", UserPreferencesConfiguration.In("kind", ClipKinds.All));
            t.HasCheckConstraint("ck_clips_hub_status", UserPreferencesConfiguration.In("hub_status", ClipStatuses.All));
        });
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Kind).HasMaxLength(16);
        builder.Property(c => c.TwitchId).HasMaxLength(128);
        builder.HasIndex(c => c.TwitchId).IsUnique();
        builder.Property(c => c.Title).HasMaxLength(200);
        builder.Property(c => c.GameName).HasMaxLength(200);
        builder.Property(c => c.CreatorName).HasMaxLength(64);
        builder.Property(c => c.VideoId).HasMaxLength(64);
        builder.Property(c => c.ThumbnailUrl).HasMaxLength(500);
        builder.Property(c => c.Url).HasMaxLength(500);
        builder.Property(c => c.HubStatus).HasMaxLength(16);
        builder.HasOne<Category>().WithMany().HasForeignKey(c => c.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Broadcast>().WithMany().HasForeignKey(c => c.StreamId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(c => c.CreatedAtTwitch).IsDescending();
        builder.HasIndex(c => c.HubStatus);
        builder.HasIndex(c => c.Title).HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}
