using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.TwitchCategoryId).HasMaxLength(32);
        builder.HasIndex(c => c.TwitchCategoryId).IsUnique();
        builder.Property(c => c.Name).HasMaxLength(200);
        builder.Property(c => c.BoxArtUrl).HasMaxLength(500);
        builder.HasIndex(c => c.LastUsedAt).IsDescending();
    }
}

internal sealed class BroadcastConfiguration : IEntityTypeConfiguration<Broadcast>
{
    public void Configure(EntityTypeBuilder<Broadcast> builder)
    {
        builder.ToTable("streams", t =>
        {
            t.HasCheckConstraint("ck_streams_status", UserPreferencesConfiguration.In("status", BroadcastStatuses.All));
            t.HasCheckConstraint("ck_streams_sync_status", UserPreferencesConfiguration.In("sync_status", SyncStatuses.All));
            // Planned streams are 1–12 h (domain rule); a broadcast imported from Twitch keeps its real length.
            t.HasCheckConstraint("ck_streams_duration", "duration_min BETWEEN 1 AND 2880");
            t.HasCheckConstraint("ck_streams_title", $"char_length(title) BETWEEN 1 AND {Broadcast.MaxTitle}");
            t.HasCheckConstraint("ck_streams_description", $"char_length(description) <= {Broadcast.MaxDescription}");
            t.HasCheckConstraint("ck_streams_tags", $"cardinality(tags) <= {Broadcast.MaxTags}");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Title).HasMaxLength(Broadcast.MaxTitle);
        builder.Property(s => s.Status).HasMaxLength(16);
        builder.Property(s => s.SyncStatus).HasMaxLength(16);
        builder.Property(s => s.Description).HasMaxLength(Broadcast.MaxDescription);
        builder.Property(s => s.Tags).HasColumnType("text[]");
        builder.Property(s => s.CancelReason).HasMaxLength(200);
        builder.Property(s => s.TwitchSegmentId).HasMaxLength(200);
        builder.Property(s => s.TwitchStreamId).HasMaxLength(64);
        builder.HasIndex(s => s.TwitchStreamId).IsUnique();
        builder.Property(s => s.SyncError).HasMaxLength(500);
        // PostgreSQL's system column xmin is the optimistic-concurrency token (ETag).
        builder.Property(s => s.Version).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();
        builder.HasIndex(s => s.StartsAt).HasFilter("deleted_at IS NULL");
        builder.HasIndex(s => new { s.Status, s.StartsAt });
        builder.HasOne<Category>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages", t => t.HasCheckConstraint("ck_outbox_messages_status", UserPreferencesConfiguration.In("status", OutboxStatuses.All)));
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Type).HasMaxLength(64);
        builder.Property(m => m.AggregateType).HasMaxLength(32);
        builder.Property(m => m.Payload).HasColumnType("jsonb");
        builder.Property(m => m.Status).HasMaxLength(16);
        builder.Property(m => m.LastError).HasMaxLength(500);
        // The processor's query: due messages only (database.md §3.2).
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt }).HasFilter("status IN ('pending', 'failed')");
        builder.HasIndex(m => new { m.AggregateType, m.AggregateId });
    }
}

internal sealed class ViewerSampleConfiguration : IEntityTypeConfiguration<ViewerSample>
{
    public void Configure(EntityTypeBuilder<ViewerSample> builder)
    {
        builder.ToTable("stream_viewer_samples");
        builder.HasKey(s => new { s.StreamId, s.SampledAt });
        // The daily retention job deletes samples older than 13 months; without this it reads the whole table (Phase 11).
        builder.HasIndex(s => s.SampledAt);
        builder.HasOne<Broadcast>().WithMany().HasForeignKey(s => s.StreamId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Category>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class StreamStatsConfiguration : IEntityTypeConfiguration<StreamStats>
{
    public void Configure(EntityTypeBuilder<StreamStats> builder)
    {
        builder.ToTable("stream_stats");
        builder.HasKey(s => s.StreamId);
        builder.Property(s => s.AvgViewers).HasPrecision(10, 1);
        builder.HasOne<Broadcast>().WithOne().HasForeignKey<StreamStats>(s => s.StreamId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ChannelDailyStatsConfiguration : IEntityTypeConfiguration<TroubleCouple.Domain.Analytics.ChannelDailyStats>
{
    public void Configure(EntityTypeBuilder<TroubleCouple.Domain.Analytics.ChannelDailyStats> builder)
    {
        builder.ToTable("channel_daily_stats");
        builder.HasKey(s => s.Date);
    }
}
