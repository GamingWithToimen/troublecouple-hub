using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClipUploads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_clips_kind",
                table: "clips");

            migrationBuilder.AddCheckConstraint(
                name: "ck_clips_kind",
                table: "clips",
                sql: "kind IN ('clip', 'highlight', 'upload')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_clips_kind",
                table: "clips");

            migrationBuilder.AddCheckConstraint(
                name: "ck_clips_kind",
                table: "clips",
                sql: "kind IN ('clip', 'highlight')");
        }
    }
}
