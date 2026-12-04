using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DropStreamElements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // StreamElements was dropped (D4b, 4 Dec 2026). It never connected, but a stray row would block the new check.
            migrationBuilder.Sql("DELETE FROM integrations WHERE provider = 'streamelements';");

            migrationBuilder.DropCheckConstraint(
                name: "ck_integrations_provider",
                table: "integrations");

            migrationBuilder.AddCheckConstraint(
                name: "ck_integrations_provider",
                table: "integrations",
                sql: "provider IN ('twitch', 'discord', 'youtube')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_integrations_provider",
                table: "integrations");

            migrationBuilder.AddCheckConstraint(
                name: "ck_integrations_provider",
                table: "integrations",
                sql: "provider IN ('twitch', 'discord', 'youtube', 'streamelements')");
        }
    }
}
