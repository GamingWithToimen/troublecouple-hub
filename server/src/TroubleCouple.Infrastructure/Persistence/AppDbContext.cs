using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TroubleCouple.Application.Abstractions;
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
using TroubleCouple.Infrastructure.Identity;

namespace TroubleCouple.Infrastructure.Persistence;

/// <summary>The one EF Core unit of work for the hub (no generic repository on top, architecture.md §5).</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<User, Role, Guid>(options), IAppDbContext, IDataProtectionKeyContext
{
    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<UserPreferences> UserPreferences => Set<UserPreferences>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<Integration> Integrations => Set<Integration>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Broadcast> Streams => Set<Broadcast>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ViewerSample> ViewerSamples => Set<ViewerSample>();

    public DbSet<StreamStats> StreamStats => Set<StreamStats>();

    public DbSet<ChannelDailyStats> ChannelDailyStats => Set<ChannelDailyStats>();

    public DbSet<Clip> Clips => Set<Clip>();

    public DbSet<DiscordGuild> DiscordGuilds => Set<DiscordGuild>();

    public DbSet<DiscordChannel> DiscordChannels => Set<DiscordChannel>();

    public DbSet<DiscordRole> DiscordRoles => Set<DiscordRole>();

    public DbSet<DiscordNotificationSettings> DiscordNotificationSettings => Set<DiscordNotificationSettings>();

    public DbSet<DiscordBotModules> DiscordBotModules => Set<DiscordBotModules>();

    public DbSet<DiscordModerationSettings> DiscordModerationSettings => Set<DiscordModerationSettings>();

    public DbSet<DiscordAnnouncement> DiscordAnnouncements => Set<DiscordAnnouncement>();

    public DbSet<DiscordDailyStats> DiscordDailyStats => Set<DiscordDailyStats>();

    public DbSet<DiscordChannelDailyStats> DiscordChannelDailyStats => Set<DiscordChannelDailyStats>();

    public DbSet<CommunityMember> CommunityMembers => Set<CommunityMember>();

    public DbSet<MemberNote> MemberNotes => Set<MemberNote>();

    public DbSet<ModerationQueueItem> ModerationQueueItems => Set<ModerationQueueItem>();

    public DbSet<ModerationAction> ModerationActions => Set<ModerationAction>();

    public DbSet<ActivityEvent> ActivityEvents => Set<ActivityEvent>();

    public DbSet<CommunityEvent> CommunityEvents => Set<CommunityEvent>();

    public DbSet<Domain.Sessions.GamingSession> GamingSessions => Set<Domain.Sessions.GamingSession>();

    public DbSet<Domain.Sessions.SessionParticipant> SessionParticipants => Set<Domain.Sessions.SessionParticipant>();

    public Task LockSessionAsync(Guid sessionId, CancellationToken cancellationToken) =>
        Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM gaming_sessions WHERE id = {sessionId} FOR UPDATE", cancellationToken);

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension("pg_trgm");

        // Identity tables get the names from database.md instead of asp_net_*.
        builder.Entity<User>().ToTable("users");
        builder.Entity<Role>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys");

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    public Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        Database.BeginTransactionAsync(cancellationToken);
}
