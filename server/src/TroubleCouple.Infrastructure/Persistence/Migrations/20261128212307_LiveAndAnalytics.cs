using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LiveAndAnalytics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "channel_daily_stats",
                columns: table => new
                {
                    date = table.Column<DateOnly>(type: "date", nullable: false),
                    followers_total = table.Column<int>(type: "integer", nullable: false),
                    subscribers_total = table.Column<int>(type: "integer", nullable: false),
                    followers_gained = table.Column<int>(type: "integer", nullable: false),
                    minutes_streamed = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_channel_daily_stats", x => x.date);
                });

            migrationBuilder.CreateTable(
                name: "stream_stats",
                columns: table => new
                {
                    stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    avg_viewers = table.Column<decimal>(type: "numeric(10,1)", precision: 10, scale: 1, nullable: false),
                    peak_viewers = table.Column<int>(type: "integer", nullable: false),
                    followers_gained = table.Column<int>(type: "integer", nullable: false),
                    chat_messages = table.Column<int>(type: "integer", nullable: false),
                    minutes_live = table.Column<int>(type: "integer", nullable: false),
                    computed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stream_stats", x => x.stream_id);
                    table.ForeignKey(
                        name: "fk_stream_stats_streams_stream_id",
                        column: x => x.stream_id,
                        principalTable: "streams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "stream_viewer_samples",
                columns: table => new
                {
                    stream_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sampled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    viewer_count = table.Column<int>(type: "integer", nullable: false),
                    chat_messages = table.Column<int>(type: "integer", nullable: false),
                    category_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stream_viewer_samples", x => new { x.stream_id, x.sampled_at });
                    table.ForeignKey(
                        name: "fk_stream_viewer_samples_categories_category_id",
                        column: x => x.category_id,
                        principalTable: "categories",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_stream_viewer_samples_streams_stream_id",
                        column: x => x.stream_id,
                        principalTable: "streams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_stream_viewer_samples_category_id",
                table: "stream_viewer_samples",
                column: "category_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "channel_daily_stats");

            migrationBuilder.DropTable(
                name: "stream_stats");

            migrationBuilder.DropTable(
                name: "stream_viewer_samples");
        }
    }
}
