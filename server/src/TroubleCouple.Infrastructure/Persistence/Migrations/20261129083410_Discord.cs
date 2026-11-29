using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Discord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "discord_posted_at",
                table: "clips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "views_milestone_notified_at",
                table: "clips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "discord_announcements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    mention = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    message = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    posted_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    discord_message_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_announcements", x => x.id);
                    table.CheckConstraint("ck_discord_announcements_status", "status IN ('pending', 'posted', 'failed')");
                });

            migrationBuilder.CreateTable(
                name: "discord_bot_modules",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    go_live_alerts = table.Column<bool>(type: "boolean", nullable: false),
                    clip_feed = table.Column<bool>(type: "boolean", nullable: false),
                    welcome_messages = table.Column<bool>(type: "boolean", nullable: false),
                    subscriber_role_sync = table.Column<bool>(type: "boolean", nullable: false),
                    birthday_shoutouts = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_bot_modules", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "discord_channel_daily_stats",
                columns: table => new
                {
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    messages = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_channel_daily_stats", x => new { x.date, x.channel_id });
                });

            migrationBuilder.CreateTable(
                name: "discord_channels",
                columns: table => new
                {
                    channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    parent_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    position = table.Column<int>(type: "integer", nullable: false),
                    voice_member_count = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_channels", x => x.channel_id);
                    table.CheckConstraint("ck_discord_channels_type", "type IN ('text', 'voice', 'announcement', 'stage', 'category')");
                });

            migrationBuilder.CreateTable(
                name: "discord_daily_stats",
                columns: table => new
                {
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    joins = table.Column<int>(type: "integer", nullable: false),
                    leaves = table.Column<int>(type: "integer", nullable: false),
                    messages = table.Column<int>(type: "integer", nullable: false),
                    automod_blocks = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_daily_stats", x => x.date);
                });

            migrationBuilder.CreateTable(
                name: "discord_guild",
                columns: table => new
                {
                    guild_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    icon_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    boost_tier = table.Column<int>(type: "integer", nullable: false),
                    boost_count = table.Column<int>(type: "integer", nullable: false),
                    created_at_discord = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    approximate_presence_count = table.Column<int>(type: "integer", nullable: false),
                    refreshed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_guild", x => x.guild_id);
                });

            migrationBuilder.CreateTable(
                name: "discord_moderation_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    automod_filter = table.Column<bool>(type: "boolean", nullable: false),
                    block_unknown_links = table.Column<bool>(type: "boolean", nullable: false),
                    caps_filter = table.Column<bool>(type: "boolean", nullable: false),
                    raid_protection = table.Column<bool>(type: "boolean", nullable: false),
                    slow_mode_general = table.Column<bool>(type: "boolean", nullable: false),
                    verification_level = table.Column<int>(type: "integer", nullable: false),
                    automod_rule_ids = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_moderation_settings", x => x.id);
                    table.CheckConstraint("ck_discord_moderation_settings_verification_level", "verification_level BETWEEN 1 AND 3");
                });

            migrationBuilder.CreateTable(
                name: "discord_notification_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    on_go_live = table.Column<bool>(type: "boolean", nullable: false),
                    on_schedule_change = table.Column<bool>(type: "boolean", nullable: false),
                    on_clip_views = table.Column<bool>(type: "boolean", nullable: false),
                    on_raid = table.Column<bool>(type: "boolean", nullable: false),
                    go_live_channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    schedule_channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    clip_channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    welcome_channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    log_channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    mention = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    template = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    welcome_template = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    schedule_message_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_notification_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "discord_roles",
                columns: table => new
                {
                    role_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    color = table.Column<int>(type: "integer", nullable: false),
                    member_count = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    managed = table.Column<bool>(type: "boolean", nullable: false),
                    synced_with_twitch = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_discord_roles", x => x.role_id);
                });

            migrationBuilder.InsertData(
                table: "discord_bot_modules",
                columns: new[] { "id", "birthday_shoutouts", "clip_feed", "created_at", "go_live_alerts", "subscriber_role_sync", "updated_at", "welcome_messages" },
                values: new object[] { new Guid("019ad000-0000-7000-8000-000000000002"), false, true, new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, true, new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true });

            migrationBuilder.InsertData(
                table: "discord_moderation_settings",
                columns: new[] { "id", "automod_filter", "automod_rule_ids", "block_unknown_links", "caps_filter", "created_at", "raid_protection", "slow_mode_general", "updated_at", "verification_level" },
                values: new object[] { new Guid("019ad000-0000-7000-8000-000000000003"), false, "{}", false, false, new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), false, false, new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), 2 });

            migrationBuilder.InsertData(
                table: "discord_notification_settings",
                columns: new[] { "id", "clip_channel_id", "created_at", "go_live_channel_id", "log_channel_id", "mention", "on_clip_views", "on_go_live", "on_raid", "on_schedule_change", "schedule_channel_id", "schedule_message_id", "template", "updated_at", "welcome_channel_id", "welcome_template" },
                values: new object[] { new Guid("019ad000-0000-7000-8000-000000000001"), null, new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, null, "none", true, true, false, true, null, null, "Hey {role}! {streamer} is live: **{title}** ({game}). Come hang out 💜", new DateTimeOffset(new DateTime(2026, 11, 29, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Welcome {member} to the Clubhouse! Say hi in #general 💜" });

            migrationBuilder.CreateIndex(
                name: "ix_discord_announcements_created_at",
                table: "discord_announcements",
                column: "created_at",
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "discord_announcements");

            migrationBuilder.DropTable(
                name: "discord_bot_modules");

            migrationBuilder.DropTable(
                name: "discord_channel_daily_stats");

            migrationBuilder.DropTable(
                name: "discord_channels");

            migrationBuilder.DropTable(
                name: "discord_daily_stats");

            migrationBuilder.DropTable(
                name: "discord_guild");

            migrationBuilder.DropTable(
                name: "discord_moderation_settings");

            migrationBuilder.DropTable(
                name: "discord_notification_settings");

            migrationBuilder.DropTable(
                name: "discord_roles");

            migrationBuilder.DropColumn(
                name: "discord_posted_at",
                table: "clips");

            migrationBuilder.DropColumn(
                name: "views_milestone_notified_at",
                table: "clips");
        }
    }
}
