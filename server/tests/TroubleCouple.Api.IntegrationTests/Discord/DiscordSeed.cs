using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TroubleCouple.Domain.Discord;
using TroubleCouple.Domain.Integrations;
using TroubleCouple.Infrastructure.Persistence;

namespace TroubleCouple.Api.IntegrationTests.Discord;

/// <summary>A connected TroubleCouple Clubhouse in the database, shaped like the prototype's sample server.</summary>
public static class DiscordSeed
{
    public const string GuildId = "4200000000000000001";
    public const string LiveNow = "1000000000000000001";
    public const string ModLog = "1000000000000000002";
    public const string General = "1000000000000000003";
    public const string StreamClips = "1000000000000000004";
    public const string StreamSchedule = "1000000000000000005";
    public const string Lobby = "1000000000000000006";
    public const string CommunityCategory = "1000000000000000007";
    public const string StreamPings = "2000000000000000001";
    public const string Moderators = "2000000000000000002";
    public const string TwitchSubscriber = "2000000000000000003";

    public const string Truncate =
        "TRUNCATE discord_guild, discord_channels, discord_roles, discord_announcements, discord_daily_stats, discord_channel_daily_stats, clips, stream_stats, outbox_messages, streams, categories, audit_log, integrations, notification_preferences, user_preferences, user_roles, user_logins, users CASCADE";

    /// <summary>The settings rows are seeded by the migration; tests reset them to the defaults.</summary>
    public const string ResetSettings =
        "UPDATE discord_notification_settings SET on_go_live = true, on_schedule_change = true, on_clip_views = true, on_raid = false, go_live_channel_id = NULL, schedule_channel_id = NULL, clip_channel_id = NULL, welcome_channel_id = NULL, log_channel_id = NULL, mention = 'none', template = 'Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜', welcome_template = 'Welcome {member} to the Clubhouse! Say hi in #general 💜', schedule_message_id = NULL; " +
        "UPDATE discord_bot_modules SET go_live_alerts = true, clip_feed = true, welcome_messages = true, subscriber_role_sync = true, birthday_shoutouts = false; " +
        "UPDATE discord_moderation_settings SET automod_filter = false, block_unknown_links = false, caps_filter = false, raid_protection = false, slow_mode_general = false, verification_level = 2, automod_rule_ids = '{}'";

    public static async Task ResetAsync(HubFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(Truncate);
        await db.Database.ExecuteSqlRawAsync(ResetSettings.Replace("{", "{{").Replace("}", "}}"));
    }

    /// <summary>Connects Discord with the B6 channels set; call after a user exists.</summary>
    public static async Task ConnectAsync(HubFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = factory.Clock.GetUtcNow();
        var userId = await db.Users.Select(u => u.Id).FirstAsync();
        var integration = await db.Integrations.SingleOrDefaultAsync(i => i.Provider == Providers.Discord);
        if (integration is null)
        {
            integration = Integration.Create(Providers.Discord);
            db.Integrations.Add(integration);
        }

        integration.ConnectServer(GuildId, "TroubleCouple Clubhouse", userId, now);
        db.DiscordGuilds.Add(new DiscordGuild
        {
            GuildId = GuildId,
            Name = "TroubleCouple Clubhouse",
            BoostTier = 2,
            BoostCount = 9,
            MemberCount = 3184,
            ApproximatePresenceCount = 248,
            CreatedAtDiscord = new DateTimeOffset(2023, 3, 4, 0, 0, 0, TimeSpan.Zero),
            RefreshedAt = now,
        });
        db.DiscordChannels.AddRange(
            new DiscordChannel { ChannelId = CommunityCategory, Name = "Community", Type = DiscordChannelTypes.Category, Position = 1 },
            new DiscordChannel { ChannelId = LiveNow, Name = "live-now", Type = DiscordChannelTypes.Text, ParentId = CommunityCategory, Position = 1 },
            new DiscordChannel { ChannelId = General, Name = "general", Type = DiscordChannelTypes.Text, ParentId = CommunityCategory, Position = 2 },
            new DiscordChannel { ChannelId = StreamClips, Name = "stream-clips", Type = DiscordChannelTypes.Text, ParentId = CommunityCategory, Position = 3 },
            new DiscordChannel { ChannelId = StreamSchedule, Name = "stream-schedule", Type = DiscordChannelTypes.Text, ParentId = CommunityCategory, Position = 4 },
            new DiscordChannel { ChannelId = ModLog, Name = "mod-log", Type = DiscordChannelTypes.Text, Position = 9 },
            new DiscordChannel { ChannelId = Lobby, Name = "Lobby", Type = DiscordChannelTypes.Voice, Position = 10 });
        db.DiscordRoles.AddRange(
            new DiscordRole { RoleId = StreamPings, Name = "Stream Pings", Color = 0xFBBF24, MemberCount = 1204, Position = 3 },
            new DiscordRole { RoleId = Moderators, Name = "Moderators", Color = 0x38BDF8, MemberCount = 7, Position = 5 },
            new DiscordRole { RoleId = TwitchSubscriber, Name = "Twitch Subscriber", Color = 0xC084FC, MemberCount = 146, Position = 4, Managed = true, SyncedWithTwitch = true });
        var settings = await db.DiscordNotificationSettings.SingleAsync();
        settings.SetChannels(LiveNow, StreamSchedule, StreamClips, null, ModLog);
        settings.SetMention("role:" + StreamPings);
        await db.SaveChangesAsync();
    }
}
