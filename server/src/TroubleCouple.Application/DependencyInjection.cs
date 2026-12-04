using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Application.Analytics;
using TroubleCouple.Application.Auth;
using TroubleCouple.Application.Clips;
using TroubleCouple.Application.Integrations;
using TroubleCouple.Application.Live;
using TroubleCouple.Application.Me;
using TroubleCouple.Application.Streams;
using TroubleCouple.Application.Team;
using TroubleCouple.Application.Workspaces;

namespace TroubleCouple.Application;

public static class DependencyInjection
{
    /// <summary>Registers the application services (use cases). One extension per module as the hub grows.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<WorkspaceService>();
        services.AddScoped<TwitchSignInService>();
        services.AddScoped<SessionService>();
        services.AddScoped<MeService>();
        services.AddScoped<TeamService>();
        services.AddScoped<Notifications.NotificationService>();
        services.AddScoped<Notifications.NotificationJobService>();
        services.AddScoped<Retention.RetentionService>();
        services.AddScoped<Workspaces.WorkspaceDeletionService>();
        services.AddScoped<Notifications.WeeklyReportService>();
        services.AddScoped<Search.SearchService>();
        services.AddScoped<IOutboxHandler, Notifications.NotificationDm.Handler>();
        services.AddScoped<IntegrationsService>();
        services.AddScoped<TwitchIntegrationService>();
        services.AddMemoryCache();
        services.AddScoped<CategoryService>();
        services.AddScoped<StreamService>();
        services.AddScoped<TwitchImportService>();
        services.AddScoped<CsvImportService>();
        services.AddSingleton<LiveTracker>();
        services.TryAddSingleton<ILiveNotifier, NullLiveNotifier>();
        services.AddScoped<LiveStreamService>();
        services.AddScoped<LiveClipService>();
        services.AddScoped<DailySnapshotService>();
        services.AddScoped<AnalyticsService>();
        services.AddScoped<ClipSyncService>();
        services.AddScoped<ClipService>();
        services.AddScoped<VodClipService>();
        services.AddScoped<ClipUploadService>();
        services.AddScoped<IOutboxHandler, TwitchVideoDeleteHandler>();
        services.AddScoped<IOutboxHandler, Discord.DiscordPostHandler>();
        services.AddScoped<IOutboxHandler, Discord.DiscordLeaveHandler>();
        services.AddScoped<Discord.DiscordRefreshService>();
        services.AddScoped<Discord.DiscordConnectService>();
        services.AddSingleton<Discord.DiscordActivityTracker>();
        services.AddScoped<Discord.DiscordEventHandler>();
        services.AddScoped<Discord.DiscordStatsService>();
        services.AddScoped<Discord.DiscordHistoryService>();
        services.AddSingleton<Community.CommunityChatCounter>();
        services.AddScoped<Community.CommunitySyncService>();
        services.AddScoped<Community.CommunityEventIngest>();
        services.AddScoped<Community.ChatterSampler>();
        services.AddScoped<Community.ModerationQueueService>();
        services.AddScoped<Community.MemberService>();
        services.AddScoped<Community.MemberActionService>();
        services.AddScoped<IOutboxHandler, Community.DiscordMemberActionHandler>();
        services.AddScoped<Community.CommunitySummaryService>();
        services.AddScoped<Community.CommunityEventService>();
        services.AddScoped<IOutboxHandler, Community.DiscordScheduledEventHandler>();
        services.AddScoped<Sessions.SessionService>();
        services.AddScoped<IOutboxHandler, Sessions.DiscordSessionPostHandler>();
        services.AddScoped<Sessions.SessionNotifications>();
        services.AddScoped<Sessions.SessionInteractionHandler>();
        services.AddScoped<IOutboxHandler, Sessions.SessionDmHandler>();
        services.AddScoped<IOutboxHandler, Sessions.SessionReminderHandler>();
        services.AddScoped<Discord.DiscordService>();
        services.AddScoped<Discord.DiscordNotificationService>();
        services.AddScoped<IOutboxHandler, Discord.DiscordScheduleHandler>();
        services.AddScoped<IOutboxHandler, Discord.DiscordAnnouncementHandler>();
        services.AddScoped<IOutboxHandler, Discord.DiscordModerationHandler>();
        services.AddScoped<Discord.DiscordAnnouncementService>();
        services.AddScoped<Discord.DiscordModerationService>();
        services.AddScoped<IOutboxHandler, TwitchScheduleUpsertHandler>();
        services.AddScoped<IOutboxHandler, TwitchScheduleCancelHandler>();
        services.AddScoped<IOutboxHandler, TwitchScheduleDeleteHandler>();
        services.AddScoped<IOutboxHandler, TwitchRevokeHandler>();
        return services;
    }
}
