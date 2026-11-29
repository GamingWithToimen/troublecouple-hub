using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Community : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "community_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    stream_id = table.Column<Guid>(type: "uuid", nullable: true),
                    gaming_session_id = table.Column<Guid>(type: "uuid", nullable: true),
                    discord_scheduled_event_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_community_events", x => x.id);
                    table.CheckConstraint("ck_community_events_type", "type IN ('discord_event', 'stream_event', 'gaming_session')");
                    table.ForeignKey(
                        name: "fk_community_events_streams_stream_id",
                        column: x => x.stream_id,
                        principalTable: "streams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_community_events_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "community_members",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    twitch_user_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    twitch_login = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    twitch_display_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    discord_user_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    discord_username = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    link_source = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    followed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    is_subscriber = table.Column<bool>(type: "boolean", nullable: false),
                    sub_tier = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    sub_months = table.Column<int>(type: "integer", nullable: false),
                    is_vip = table.Column<bool>(type: "boolean", nullable: false),
                    is_moderator = table.Column<bool>(type: "boolean", nullable: false),
                    is_banned = table.Column<bool>(type: "boolean", nullable: false),
                    banned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    joined_discord_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    chat_message_count = table.Column<int>(type: "integer", nullable: false),
                    first_chat_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    watch_minutes_estimate = table.Column<int>(type: "integer", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_community_members", x => x.id);
                    table.CheckConstraint("ck_community_members_identity", "twitch_user_id IS NOT NULL OR discord_user_id IS NOT NULL");
                    table.CheckConstraint("ck_community_members_link_source", "link_source IS NULL OR link_source IN ('manual', 'discord_connection', 'name_match')");
                });

            migrationBuilder.CreateTable(
                name: "activity_events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    actor_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    data = table.Column<string>(type: "jsonb", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source_event_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_activity_events", x => x.id);
                    table.CheckConstraint("ck_activity_events_type", "type IN ('follow', 'subscribe', 'resubscribe', 'gift_subs', 'raid', 'discord_join')");
                    table.ForeignKey(
                        name: "fk_activity_events_community_members_member_id",
                        column: x => x.member_id,
                        principalTable: "community_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "member_notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    body = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_member_notes", x => x.id);
                    table.ForeignKey(
                        name: "fk_member_notes_community_members_member_id",
                        column: x => x.member_id,
                        principalTable: "community_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_member_notes_users_author_user_id",
                        column: x => x.author_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "moderation_actions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    duration_sec = table.Column<int>(type: "integer", nullable: true),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    performed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    performed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moderation_actions", x => x.id);
                    table.CheckConstraint("ck_moderation_actions_action", "action IN ('timeout', 'ban', 'unban', 'vip_add', 'vip_remove', 'message_deny')");
                    table.CheckConstraint("ck_moderation_actions_platform", "platform IN ('twitch', 'discord')");
                    table.CheckConstraint("ck_moderation_actions_result", "result IN ('succeeded', 'failed')");
                    table.ForeignKey(
                        name: "fk_moderation_actions_community_members_member_id",
                        column: x => x.member_id,
                        principalTable: "community_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_moderation_actions_users_performed_by_user_id",
                        column: x => x.performed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "moderation_queue_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    external_message_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    author_twitch_user_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    author_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    message_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    held_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    resolved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moderation_queue_items", x => x.id);
                    table.CheckConstraint("ck_moderation_queue_items_platform", "platform = 'twitch'");
                    table.CheckConstraint("ck_moderation_queue_items_status", "status IN ('pending', 'allowed', 'denied', 'expired')");
                    table.ForeignKey(
                        name: "fk_moderation_queue_items_community_members_member_id",
                        column: x => x.member_id,
                        principalTable: "community_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_moderation_queue_items_users_resolved_by_user_id",
                        column: x => x.resolved_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_activity_events_member_id",
                table: "activity_events",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_activity_events_occurred_at",
                table: "activity_events",
                column: "occurred_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_activity_events_source_event_id",
                table: "activity_events",
                column: "source_event_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_community_events_created_by_user_id",
                table: "community_events",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_community_events_starts_at",
                table: "community_events",
                column: "starts_at");

            migrationBuilder.CreateIndex(
                name: "ix_community_events_stream_id",
                table: "community_events",
                column: "stream_id");

            migrationBuilder.CreateIndex(
                name: "ix_community_members_discord_user_id",
                table: "community_members",
                column: "discord_user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_community_members_discord_username",
                table: "community_members",
                column: "discord_username")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_community_members_last_seen_at",
                table: "community_members",
                column: "last_seen_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_community_members_twitch_login",
                table: "community_members",
                column: "twitch_login")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_community_members_twitch_user_id",
                table: "community_members",
                column: "twitch_user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_member_notes_author_user_id",
                table: "member_notes",
                column: "author_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_member_notes_member_id_created_at",
                table: "member_notes",
                columns: new[] { "member_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_member_id",
                table: "moderation_actions",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_performed_at",
                table: "moderation_actions",
                column: "performed_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_moderation_actions_performed_by_user_id",
                table: "moderation_actions",
                column: "performed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_queue_items_external_message_id",
                table: "moderation_queue_items",
                column: "external_message_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_moderation_queue_items_member_id",
                table: "moderation_queue_items",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_queue_items_resolved_by_user_id",
                table: "moderation_queue_items",
                column: "resolved_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_queue_items_status_held_at",
                table: "moderation_queue_items",
                columns: new[] { "status", "held_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activity_events");

            migrationBuilder.DropTable(
                name: "community_events");

            migrationBuilder.DropTable(
                name: "member_notes");

            migrationBuilder.DropTable(
                name: "moderation_actions");

            migrationBuilder.DropTable(
                name: "moderation_queue_items");

            migrationBuilder.DropTable(
                name: "community_members");
        }
    }
}
