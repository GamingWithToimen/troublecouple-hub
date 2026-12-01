using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Sessions;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class GamingSessionConfiguration : IEntityTypeConfiguration<GamingSession>
{
    public void Configure(EntityTypeBuilder<GamingSession> builder)
    {
        builder.ToTable("gaming_sessions", t =>
        {
            t.HasCheckConstraint("ck_gaming_sessions_status", UserPreferencesConfiguration.In("status", SessionStatuses.All));
            t.HasCheckConstraint("ck_gaming_sessions_platform", UserPreferencesConfiguration.In("platform", SessionPlatforms.All));
            t.HasCheckConstraint("ck_gaming_sessions_audience", UserPreferencesConfiguration.In("audience", SessionAudiences.All));
            t.HasCheckConstraint("ck_gaming_sessions_title", $"char_length(title) BETWEEN 1 AND {GamingSession.TitleMaxLength}");
            t.HasCheckConstraint("ck_gaming_sessions_max_players", $"max_players BETWEEN {GamingSession.MinPlayers} AND {GamingSession.MaxPlayersLimit}");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Title).HasMaxLength(GamingSession.TitleMaxLength);
        builder.Property(s => s.Platform).HasMaxLength(16);
        builder.Property(s => s.Audience).HasMaxLength(16);
        builder.Property(s => s.Status).HasMaxLength(16);
        builder.Property(s => s.Notes).HasMaxLength(GamingSession.NotesMaxLength);
        builder.Property(s => s.ResultText).HasMaxLength(GamingSession.ResultMaxLength);
        builder.Property(s => s.VoiceChannelId).HasMaxLength(32);
        builder.Property(s => s.DiscordMessageId).HasMaxLength(32);
        // PostgreSQL's system column xmin is the optimistic-concurrency token (ETag), as for streams.
        builder.Property(s => s.Version).HasColumnName("xmin").HasColumnType("xid").IsRowVersion();
        builder.HasOne<Category>().WithMany().HasForeignKey(s => s.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(s => s.HostUserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(s => s.Participants).WithOne().HasForeignKey(p => p.SessionId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Participants).HasField("_participants").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(s => s.StartsAt);
    }
}

internal sealed class SessionParticipantConfiguration : IEntityTypeConfiguration<SessionParticipant>
{
    public void Configure(EntityTypeBuilder<SessionParticipant> builder)
    {
        builder.ToTable("session_participants", t =>
        {
            t.HasCheckConstraint("ck_session_participants_status", UserPreferencesConfiguration.In("status", ParticipantStatuses.All));
            t.HasCheckConstraint("ck_session_participants_source", UserPreferencesConfiguration.In("source", ParticipantSources.All));
            // A player is a community member (Discord) or a hub user (team member), never both.
            t.HasCheckConstraint("ck_session_participants_who", "(member_id IS NULL) <> (user_id IS NULL)");
            t.HasCheckConstraint("ck_session_participants_waitlist", "(status = 'waitlisted') = (waitlist_position IS NOT NULL)");
        });
        builder.HasKey(p => p.Id);
        // The id is made in the domain, so a participant found through the session's collection is new (Added), not an update.
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Status).HasMaxLength(16);
        builder.Property(p => p.Source).HasMaxLength(16);
        builder.HasOne<CommunityMember>().WithMany().HasForeignKey(p => p.MemberId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => new { p.SessionId, p.MemberId }).IsUnique().HasFilter("member_id IS NOT NULL");
        builder.HasIndex(p => new { p.SessionId, p.UserId }).IsUnique().HasFilter("user_id IS NOT NULL");
    }
}
