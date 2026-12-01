using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Sessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "session_channel_id",
                table: "discord_notification_settings",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "gaming_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    platform = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    max_players = table.Column<int>(type: "integer", nullable: false),
                    host_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    voice_channel_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    audience = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    result_text = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    mvp_participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    discord_message_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    reminder_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_gaming_sessions", x => x.id);
                    table.CheckConstraint("ck_gaming_sessions_audience", "audience IN ('everyone', 'discord_members', 'subscribers', 'vips_and_mods')");
                    table.CheckConstraint("ck_gaming_sessions_max_players", "max_players BETWEEN 2 AND 32");
                    table.CheckConstraint("ck_gaming_sessions_platform", "platform IN ('pc', 'cross_play', 'playstation', 'xbox', 'switch', 'browser')");
                    table.CheckConstraint("ck_gaming_sessions_status", "status IN ('scheduled', 'cancelled', 'completed')");
                    table.CheckConstraint("ck_gaming_sessions_title", "char_length(title) BETWEEN 1 AND 80");
                    table.ForeignKey(
                        name: "fk_gaming_sessions_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_gaming_sessions_users_host_user_id",
                        column: x => x.host_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "session_participants",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    member_id = table.Column<Guid>(type: "uuid", nullable: true),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    waitlist_position = table.Column<int>(type: "integer", nullable: true),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_participants", x => x.id);
                    table.CheckConstraint("ck_session_participants_source", "source IN ('hub', 'discord')");
                    table.CheckConstraint("ck_session_participants_status", "status IN ('joined', 'waitlisted')");
                    table.CheckConstraint("ck_session_participants_waitlist", "(status = 'waitlisted') = (waitlist_position IS NOT NULL)");
                    table.CheckConstraint("ck_session_participants_who", "(member_id IS NULL) <> (user_id IS NULL)");
                    table.ForeignKey(
                        name: "fk_session_participants_community_members_member_id",
                        column: x => x.member_id,
                        principalTable: "community_members",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_session_participants_gaming_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "gaming_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_session_participants_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "discord_notification_settings",
                keyColumn: "id",
                keyValue: new Guid("019ad000-0000-7000-8000-000000000001"),
                column: "session_channel_id",
                value: null);

            migrationBuilder.CreateIndex(
                name: "ix_community_events_gaming_session_id",
                table: "community_events",
                column: "gaming_session_id");

            migrationBuilder.CreateIndex(
                name: "ix_gaming_sessions_category_id",
                table: "gaming_sessions",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_gaming_sessions_host_user_id",
                table: "gaming_sessions",
                column: "host_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_gaming_sessions_starts_at",
                table: "gaming_sessions",
                column: "starts_at");

            migrationBuilder.CreateIndex(
                name: "ix_session_participants_member_id",
                table: "session_participants",
                column: "member_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_participants_session_id_member_id",
                table: "session_participants",
                columns: new[] { "session_id", "member_id" },
                unique: true,
                filter: "member_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_session_participants_session_id_user_id",
                table: "session_participants",
                columns: new[] { "session_id", "user_id" },
                unique: true,
                filter: "user_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_session_participants_user_id",
                table: "session_participants",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "fk_community_events_gaming_sessions_gaming_session_id",
                table: "community_events",
                column: "gaming_session_id",
                principalTable: "gaming_sessions",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_community_events_gaming_sessions_gaming_session_id",
                table: "community_events");

            migrationBuilder.DropTable(
                name: "session_participants");

            migrationBuilder.DropTable(
                name: "gaming_sessions");

            migrationBuilder.DropIndex(
                name: "ix_community_events_gaming_session_id",
                table: "community_events");

            migrationBuilder.DropColumn(
                name: "session_channel_id",
                table: "discord_notification_settings");
        }
    }
}
