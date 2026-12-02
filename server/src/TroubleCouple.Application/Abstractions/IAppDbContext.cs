using Microsoft.EntityFrameworkCore;
using TroubleCouple.Domain.Analytics;
using TroubleCouple.Domain.Auditing;
using TroubleCouple.Domain.Clips;
using TroubleCouple.Domain.Community;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Domain.Outbox;
using TroubleCouple.Domain.Streams;
using TroubleCouple.Domain.Users;
using TroubleCouple.Domain.Workspaces;

namespace TroubleCouple.Application.Abstractions;

/// <summary>The application's view of the database; implemented by the Infrastructure DbContext (architecture.md §5).</summary>
public interface IAppDbContext
{
    DbSet<Workspace> Workspaces { get; }

    DbSet<UserPreferences> UserPreferences { get; }

    DbSet<NotificationPreference> NotificationPreferences { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<Integration> Integrations { get; }

    DbSet<AuditLogEntry> AuditLog { get; }

    DbSet<Category> Categories { get; }

    DbSet<Broadcast> Streams { get; }

    DbSet<OutboxMessage> OutboxMessages { get; }

    DbSet<ViewerSample> ViewerSamples { get; }

    DbSet<StreamStats> StreamStats { get; }

    DbSet<ChannelDailyStats> ChannelDailyStats { get; }

    DbSet<Clip> Clips { get; }

    DbSet<DiscordGuild> DiscordGuilds { get; }

    DbSet<DiscordChannel> DiscordChannels { get; }

    DbSet<DiscordRole> DiscordRoles { get; }

    DbSet<DiscordNotificationSettings> DiscordNotificationSettings { get; }

    DbSet<DiscordBotModules> DiscordBotModules { get; }

    DbSet<DiscordModerationSettings> DiscordModerationSettings { get; }

    DbSet<DiscordAnnouncement> DiscordAnnouncements { get; }

    DbSet<DiscordDailyStats> DiscordDailyStats { get; }

    DbSet<DiscordChannelDailyStats> DiscordChannelDailyStats { get; }

    DbSet<CommunityMember> CommunityMembers { get; }

    DbSet<MemberNote> MemberNotes { get; }

    DbSet<ModerationQueueItem> ModerationQueueItems { get; }

    DbSet<ModerationAction> ModerationActions { get; }

    DbSet<ActivityEvent> ActivityEvents { get; }

    DbSet<CommunityEvent> CommunityEvents { get; }

    DbSet<Domain.Sessions.GamingSession> GamingSessions { get; }

    DbSet<Domain.Sessions.SessionParticipant> SessionParticipants { get; }

    /// <summary><c>SELECT … FOR UPDATE</c> on the session row; only meaningful inside <see cref="BeginTransactionAsync"/>.</summary>
    Task LockSessionAsync(Guid sessionId, CancellationToken cancellationToken);

    Microsoft.EntityFrameworkCore.ChangeTracking.ChangeTracker ChangeTracker { get; }

    /// <summary>A database transaction for work that must land together or not at all.</summary>
    Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
