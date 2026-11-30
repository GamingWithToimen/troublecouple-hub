using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class CommunityMemberConfiguration : IEntityTypeConfiguration<CommunityMember>
{
    public void Configure(EntityTypeBuilder<CommunityMember> builder)
    {
        builder.ToTable("community_members", t =>
        {
            t.HasCheckConstraint("ck_community_members_link_source", $"link_source IS NULL OR {UserPreferencesConfiguration.In("link_source", LinkSources.All)}");
            t.HasCheckConstraint("ck_community_members_identity", "twitch_user_id IS NOT NULL OR discord_user_id IS NOT NULL");
        });
        builder.HasKey(m => m.Id);
        builder.Property(m => m.TwitchUserId).HasMaxLength(32);
        builder.HasIndex(m => m.TwitchUserId).IsUnique();
        builder.Property(m => m.TwitchLogin).HasMaxLength(64);
        builder.Property(m => m.TwitchDisplayName).HasMaxLength(64);
        builder.Property(m => m.DiscordUserId).HasMaxLength(32);
        builder.HasIndex(m => m.DiscordUserId).IsUnique();
        builder.Property(m => m.DiscordUsername).HasMaxLength(64);
        builder.Property(m => m.LinkSource).HasMaxLength(24);
        builder.Property(m => m.SubTier).HasMaxLength(8);
        // Search runs lower(column) LIKE '%term%'; trigram GIN indexes on lower(...) are created in the CommunityFollowUps
        // migration (EF cannot model expression indexes).
        builder.HasIndex(m => m.LastSeenAt).IsDescending();
        builder.Ignore(m => m.Name);
        builder.Ignore(m => m.DisplayRole);
        builder.Ignore(m => m.IsLinked);
    }
}

internal sealed class MemberNoteConfiguration : IEntityTypeConfiguration<MemberNote>
{
    public void Configure(EntityTypeBuilder<MemberNote> builder)
    {
        builder.ToTable("member_notes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Body).HasMaxLength(MemberNote.MaxLength);
        builder.HasOne<CommunityMember>().WithMany().HasForeignKey(n => n.MemberId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.AuthorUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(n => new { n.MemberId, n.CreatedAt });
    }
}

internal sealed class ModerationQueueItemConfiguration : IEntityTypeConfiguration<ModerationQueueItem>
{
    public void Configure(EntityTypeBuilder<ModerationQueueItem> builder)
    {
        builder.ToTable("moderation_queue_items", t =>
        {
            t.HasCheckConstraint("ck_moderation_queue_items_status", UserPreferencesConfiguration.In("status", QueueStatuses.All));
            t.HasCheckConstraint("ck_moderation_queue_items_platform", "platform = 'twitch'");
        });
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Platform).HasMaxLength(16);
        builder.Property(i => i.ExternalMessageId).HasMaxLength(128);
        builder.HasIndex(i => i.ExternalMessageId).IsUnique();
        builder.Property(i => i.AuthorTwitchUserId).HasMaxLength(32);
        builder.Property(i => i.AuthorName).HasMaxLength(64);
        builder.Property(i => i.MessageText).HasMaxLength(1000);
        builder.Property(i => i.Reason).HasMaxLength(200);
        builder.Property(i => i.Status).HasMaxLength(16);
        builder.HasOne<CommunityMember>().WithMany().HasForeignKey(i => i.MemberId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(i => i.ResolvedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(i => new { i.Status, i.HeldAt });
    }
}

internal sealed class ModerationActionConfiguration : IEntityTypeConfiguration<ModerationAction>
{
    public void Configure(EntityTypeBuilder<ModerationAction> builder)
    {
        builder.ToTable("moderation_actions", t =>
        {
            t.HasCheckConstraint("ck_moderation_actions_platform", UserPreferencesConfiguration.In("platform", ModerationPlatforms.All));
            t.HasCheckConstraint("ck_moderation_actions_action", UserPreferencesConfiguration.In("action", ModerationActions.All));
            t.HasCheckConstraint("ck_moderation_actions_result", UserPreferencesConfiguration.In("result", ModerationResults.All));
        });
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Platform).HasMaxLength(16);
        builder.Property(a => a.Action).HasMaxLength(16);
        builder.Property(a => a.Reason).HasMaxLength(500);
        builder.Property(a => a.Result).HasMaxLength(16);
        builder.Property(a => a.Error).HasMaxLength(500);
        builder.HasOne<CommunityMember>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.PerformedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(a => a.PerformedAt).IsDescending();
    }
}

internal sealed class ActivityEventConfiguration : IEntityTypeConfiguration<ActivityEvent>
{
    public void Configure(EntityTypeBuilder<ActivityEvent> builder)
    {
        builder.ToTable("activity_events", t => t.HasCheckConstraint("ck_activity_events_type", UserPreferencesConfiguration.In("type", ActivityTypes.All)));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Type).HasMaxLength(16);
        builder.Property(a => a.ActorName).HasMaxLength(64);
        builder.Property(a => a.Data).HasColumnType("jsonb");
        builder.Property(a => a.SourceEventId).HasMaxLength(128);
        builder.HasIndex(a => a.SourceEventId).IsUnique();
        builder.HasIndex(a => a.OccurredAt).IsDescending();
        builder.HasOne<CommunityMember>().WithMany().HasForeignKey(a => a.MemberId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class CommunityEventConfiguration : IEntityTypeConfiguration<CommunityEvent>
{
    public void Configure(EntityTypeBuilder<CommunityEvent> builder)
    {
        builder.ToTable("community_events", t => t.HasCheckConstraint("ck_community_events_type", UserPreferencesConfiguration.In("type", CommunityEventTypes.All)));
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Name).HasMaxLength(CommunityEvent.NameMaxLength);
        builder.Property(e => e.Type).HasMaxLength(16);
        builder.Property(e => e.DiscordScheduledEventId).HasMaxLength(32);
        builder.HasOne<Broadcast>().WithMany().HasForeignKey(e => e.StreamId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Domain.Sessions.GamingSession>().WithMany().HasForeignKey(e => e.GamingSessionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(e => e.StartsAt);
    }
}
