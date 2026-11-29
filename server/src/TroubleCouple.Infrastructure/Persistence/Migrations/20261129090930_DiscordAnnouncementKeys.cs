using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DiscordAnnouncementKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "idempotency_key",
                table: "discord_announcements",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_discord_announcements_posted_by_user_id_idempotency_key",
                table: "discord_announcements",
                columns: new[] { "posted_by_user_id", "idempotency_key" },
                unique: true,
                filter: "idempotency_key IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_discord_announcements_posted_by_user_id_idempotency_key",
                table: "discord_announcements");

            migrationBuilder.DropColumn(
                name: "idempotency_key",
                table: "discord_announcements");
        }
    }
}
