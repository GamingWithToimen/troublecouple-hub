using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ClipMilestoneBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Review C1: clips that passed 1,000 views before the Discord phase are never announced as new milestones.
            migrationBuilder.Sql("UPDATE clips SET views_milestone_notified_at = now() WHERE view_count >= 1000 AND views_milestone_notified_at IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
