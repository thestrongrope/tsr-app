using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class QuizCompetitionBanners : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "competition_banners",
                schema: "assessment",
                columns: table => new
                {
                    competition_id = table.Column<int>(type: "integer", nullable: false),
                    key = table.Column<string>(type: "citext", nullable: false),
                    content_type = table.Column<string>(type: "citext", nullable: false),
                    image = table.Column<byte[]>(type: "bytea", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_banners", x => x.competition_id);
                    table.ForeignKey(
                        name: "FK_competition_banners_competitions_competition_id",
                        column: x => x.competition_id,
                        principalSchema: "assessment",
                        principalTable: "competitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "competition_banners",
                schema: "assessment");
        }
    }
}
