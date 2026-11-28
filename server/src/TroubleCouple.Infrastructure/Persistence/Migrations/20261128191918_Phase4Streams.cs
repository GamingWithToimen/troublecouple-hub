using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase4Streams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    twitch_category_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    box_art_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    aggregate_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    aggregate_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payload = table.Column<string>(type: "jsonb", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                    table.CheckConstraint("ck_outbox_messages_status", "status IN ('pending', 'processing', 'succeeded', 'failed')");
                });

            migrationBuilder.CreateTable(
                name: "streams",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(140)", maxLength: 140, nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_min = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    tags = table.Column<List<string>>(type: "text[]", nullable: false),
                    post_discord_alert = table.Column<bool>(type: "boolean", nullable: false),
                    cancel_reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    twitch_segment_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    twitch_stream_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    actual_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    actual_ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sync_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sync_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_streams", x => x.id);
                    table.CheckConstraint("ck_streams_description", "char_length(description) <= 300");
                    table.CheckConstraint("ck_streams_duration", "duration_min BETWEEN 60 AND 720");
                    table.CheckConstraint("ck_streams_status", "status IN ('draft', 'scheduled', 'live', 'ended', 'cancelled')");
                    table.CheckConstraint("ck_streams_sync_status", "sync_status IN ('not_synced', 'pending', 'synced', 'failed')");
                    table.CheckConstraint("ck_streams_tags", "cardinality(tags) <= 10");
                    table.CheckConstraint("ck_streams_title", "char_length(title) BETWEEN 1 AND 140");
                    table.ForeignKey(
                        name: "fk_streams_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_streams_users_created_by_user_id",
                        column: x => x.created_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_categories_last_used_at",
                table: "categories",
                column: "last_used_at",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_categories_twitch_category_id",
                table: "categories",
                column: "twitch_category_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_aggregate_type_aggregate_id",
                table: "outbox_messages",
                columns: new[] { "aggregate_type", "aggregate_id" });

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_status_next_attempt_at",
                table: "outbox_messages",
                columns: new[] { "status", "next_attempt_at" },
                filter: "status IN ('pending', 'failed')");

            migrationBuilder.CreateIndex(
                name: "ix_streams_category_id",
                table: "streams",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_streams_created_by_user_id",
                table: "streams",
                column: "created_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_streams_starts_at",
                table: "streams",
                column: "starts_at",
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_streams_status_starts_at",
                table: "streams",
                columns: new[] { "status", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_streams_twitch_stream_id",
                table: "streams",
                column: "twitch_stream_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbox_messages");

            migrationBuilder.DropTable(
                name: "streams");

            migrationBuilder.DropTable(
                name: "categories");
        }
    }
}
