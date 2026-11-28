using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Clips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateTable(
                name: "clips",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    twitch_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true),
                    game_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    creator_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    stream_id = table.Column<Guid>(type: "uuid", nullable: true),
                    video_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at_twitch = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration_sec = table.Column<int>(type: "integer", nullable: false),
                    view_count = table.Column<int>(type: "integer", nullable: false),
                    views_first24h = table.Column<int>(type: "integer", nullable: false),
                    thumbnail_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    hub_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    last_synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clips", x => x.id);
                    table.CheckConstraint("ck_clips_hub_status", "hub_status IN ('published', 'processing', 'draft', 'archived')");
                    table.CheckConstraint("ck_clips_kind", "kind IN ('clip', 'highlight')");
                    table.ForeignKey(
                        name: "fk_clips_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_clips_streams_stream_id",
                        column: x => x.stream_id,
                        principalTable: "streams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_clips_category_id",
                table: "clips",
                column: "category_id");

            migrationBuilder.CreateIndex(
                name: "ix_clips_created_at_twitch",
                table: "clips",
                column: "created_at_twitch",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "ix_clips_hub_status",
                table: "clips",
                column: "hub_status");

            migrationBuilder.CreateIndex(
                name: "ix_clips_stream_id",
                table: "clips",
                column: "stream_id");

            migrationBuilder.CreateIndex(
                name: "ix_clips_title",
                table: "clips",
                column: "title")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_clips_twitch_id",
                table: "clips",
                column: "twitch_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "clips");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
        }
    }
}
