using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CommunityFollowUps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_community_members_discord_username",
                table: "community_members");

            migrationBuilder.DropIndex(
                name: "ix_community_members_twitch_login",
                table: "community_members");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "left_discord_at",
                table: "community_members",
                type: "timestamp with time zone",
                nullable: true);

            // Search runs lower(column) LIKE '%term%'; these trigram indexes serve it.
            migrationBuilder.Sql("CREATE INDEX ix_community_members_twitch_login_lower ON community_members USING gin (lower(twitch_login) gin_trgm_ops);");
            migrationBuilder.Sql("CREATE INDEX ix_community_members_twitch_display_name_lower ON community_members USING gin (lower(twitch_display_name) gin_trgm_ops);");
            migrationBuilder.Sql("CREATE INDEX ix_community_members_discord_username_lower ON community_members USING gin (lower(discord_username) gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_community_members_twitch_login_lower;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_community_members_twitch_display_name_lower;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_community_members_discord_username_lower;");

            migrationBuilder.DropColumn(
                name: "left_discord_at",
                table: "community_members");

            migrationBuilder.CreateIndex(
                name: "ix_community_members_discord_username",
                table: "community_members",
                column: "discord_username")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_community_members_twitch_login",
                table: "community_members",
                column: "twitch_login")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });
        }
    }
}
