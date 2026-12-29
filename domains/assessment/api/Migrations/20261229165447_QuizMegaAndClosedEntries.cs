using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class QuizMegaAndClosedEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "entries_closed_at",
                schema: "assessment",
                table: "competitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "warned_for",
                schema: "assessment",
                table: "competition_episodes",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "entries_closed_at",
                schema: "assessment",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "warned_for",
                schema: "assessment",
                table: "competition_episodes");
        }
    }
}
