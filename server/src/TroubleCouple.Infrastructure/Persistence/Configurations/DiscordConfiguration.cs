using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TroubleCouple.Domain.Discord;

namespace TroubleCouple.Infrastructure.Persistence.Configurations;

internal sealed class DiscordGuildConfiguration : IEntityTypeConfiguration<DiscordGuild>
{
    public void Configure(EntityTypeBuilder<DiscordGuild> builder)
    {
        builder.ToTable("discord_guild");
        builder.HasKey(g => g.GuildId);
        builder.Property(g => g.GuildId).HasMaxLength(32);
        builder.Property(g => g.Name).HasMaxLength(100);
        builder.Property(g => g.IconUrl).HasMaxLength(500);
        builder.Ignore(g => g.UploadLimitBytes);
    }
}

internal sealed class DiscordChannelConfiguration : IEntityTypeConfiguration<DiscordChannel>
{
    public void Configure(EntityTypeBuilder<DiscordChannel> builder)
    {
        builder.ToTable("discord_channels", t => t.HasCheckConstraint("ck_discord_channels_type", UserPreferencesConfiguration.In("type", DiscordChannelTypes.All)));
        builder.HasKey(c => c.ChannelId);
        builder.Property(c => c.ChannelId).HasMaxLength(32);
        builder.Property(c => c.Name).HasMaxLength(100);
        builder.Property(c => c.Type).HasMaxLength(16);
        builder.Property(c => c.ParentId).HasMaxLength(32);
    }
}

internal sealed class DiscordRoleConfiguration : IEntityTypeConfiguration<DiscordRole>
{
    public void Configure(EntityTypeBuilder<DiscordRole> builder)
    {
        builder.ToTable("discord_roles");
        builder.HasKey(r => r.RoleId);
        builder.Property(r => r.RoleId).HasMaxLength(32);
        builder.Property(r => r.Name).HasMaxLength(100);
    }
}

internal sealed class DiscordNotificationSettingsConfiguration : IEntityTypeConfiguration<DiscordNotificationSettings>
{
    public void Configure(EntityTypeBuilder<DiscordNotificationSettings> builder)
    {
        builder.ToTable("discord_notification_settings");
        builder.HasKey(s => s.Id);
        foreach (var p in new[] { "GoLiveChannelId", "ScheduleChannelId", "ClipChannelId", "WelcomeChannelId", "LogChannelId", "ScheduleMessageId" })
        {
            builder.Property(p).HasMaxLength(32);
        }

        builder.Property(s => s.Mention).HasMaxLength(48);
        builder.Property(s => s.Template).HasMaxLength(DiscordTemplate.MaxLength);
        builder.Property(s => s.WelcomeTemplate).HasMaxLength(DiscordTemplate.MaxLength);
        var seeded = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
        builder.HasData(new
        {
            Id = DiscordNotificationSettings.SeedId,
            OnGoLive = true,
            OnScheduleChange = true,
            OnClipViews = true,
            OnRaid = false,
            Mention = DiscordMention.None,
            Template = DiscordTemplate.DefaultGoLive,
            WelcomeTemplate = DiscordTemplate.DefaultWelcome,
            CreatedAt = seeded,
            UpdatedAt = seeded,
        });
    }
}

internal sealed class DiscordBotModulesConfiguration : IEntityTypeConfiguration<DiscordBotModules>
{
    public void Configure(EntityTypeBuilder<DiscordBotModules> builder)
    {
        builder.ToTable("discord_bot_modules");
        builder.HasKey(s => s.Id);
        var seeded = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
        builder.HasData(new
        {
            Id = DiscordBotModules.SeedId,
            GoLiveAlerts = true,
            ClipFeed = true,
            WelcomeMessages = true,
            SubscriberRoleSync = true,
            BirthdayShoutouts = false,
            CreatedAt = seeded,
            UpdatedAt = seeded,
        });
    }
}

internal sealed class DiscordModerationSettingsConfiguration : IEntityTypeConfiguration<DiscordModerationSettings>
{
    public void Configure(EntityTypeBuilder<DiscordModerationSettings> builder)
    {
        builder.ToTable("discord_moderation_settings", t => t.HasCheckConstraint("ck_discord_moderation_settings_verification_level", "verification_level BETWEEN 1 AND 3"));
        builder.HasKey(s => s.Id);
        builder.Property(s => s.AutomodRuleIds)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, (JsonSerializerOptions?)null) ?? new Dictionary<string, string>(),
                new ValueComparer<Dictionary<string, string>>((a, b) => a!.Count == b!.Count && !a.Except(b).Any(), v => v.Count, v => new Dictionary<string, string>(v)));
        var seeded = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
        builder.HasData(new
        {
            Id = DiscordModerationSettings.SeedId,
            AutomodFilter = false,
            BlockUnknownLinks = false,
            CapsFilter = false,
            RaidProtection = false,
            SlowModeGeneral = false,
            VerificationLevel = 2,
            AutomodRuleIds = new Dictionary<string, string>(),
            CreatedAt = seeded,
            UpdatedAt = seeded,
        });
    }
}

internal sealed class DiscordAnnouncementConfiguration : IEntityTypeConfiguration<DiscordAnnouncement>
{
    public void Configure(EntityTypeBuilder<DiscordAnnouncement> builder)
    {
        builder.ToTable("discord_announcements", t => t.HasCheckConstraint("ck_discord_announcements_status", UserPreferencesConfiguration.In("status", DiscordAnnouncementStatuses.All)));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.ChannelId).HasMaxLength(32);
        builder.Property(a => a.Mention).HasMaxLength(48);
        builder.Property(a => a.Message).HasMaxLength(DiscordTemplate.MaxLength);
        builder.Property(a => a.Status).HasMaxLength(16);
        builder.Property(a => a.DiscordMessageId).HasMaxLength(32);
        builder.Property(a => a.Error).HasMaxLength(500);
        builder.HasIndex(a => a.CreatedAt).IsDescending();
        builder.Property(a => a.IdempotencyKey).HasMaxLength(100);
        builder.HasIndex(a => new { a.PostedByUserId, a.IdempotencyKey }).IsUnique().HasFilter("idempotency_key IS NOT NULL");
    }
}

internal sealed class DiscordDailyStatsConfiguration : IEntityTypeConfiguration<DiscordDailyStats>
{
    public void Configure(EntityTypeBuilder<DiscordDailyStats> builder)
    {
        builder.ToTable("discord_daily_stats");
        builder.HasKey(s => s.Date);
    }
}

internal sealed class DiscordChannelDailyStatsConfiguration : IEntityTypeConfiguration<DiscordChannelDailyStats>
{
    public void Configure(EntityTypeBuilder<DiscordChannelDailyStats> builder)
    {
        builder.ToTable("discord_channel_daily_stats");
        builder.HasKey(s => new { s.Date, s.ChannelId });
        builder.Property(s => s.ChannelId).HasMaxLength(32);
    }
}
