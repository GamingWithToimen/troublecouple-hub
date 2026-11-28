using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TroubleCouple.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ImportedBroadcasts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_streams_duration",
                table: "streams");

            migrationBuilder.AlterColumn<Guid>(
                name: "category_id",
                table: "streams",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddCheckConstraint(
                name: "ck_streams_duration",
                table: "streams",
                sql: "duration_min BETWEEN 1 AND 2880");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_streams_duration",
                table: "streams");

            migrationBuilder.AlterColumn<Guid>(
                name: "category_id",
                table: "streams",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_streams_duration",
                table: "streams",
                sql: "duration_min BETWEEN 60 AND 720");
        }
    }
}
