using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class StreamRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "revision",
                table: "streams",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "revision",
                table: "streams");
        }
    }
}
