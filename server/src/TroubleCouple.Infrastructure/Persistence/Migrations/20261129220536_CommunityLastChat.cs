using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommunityLastChat : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_chat_at",
                table: "community_members",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "last_chat_at",
                table: "community_members");
        }
    }
}
