using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class QuizPicturesAndThemes : Migration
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

            migrationBuilder.CreateTable(
                name: "competition_pictures",
                schema: "assessment",
                columns: table => new
                {
                    competition_id = table.Column<int>(type: "integer", nullable: false),
                    slot = table.Column<string>(type: "citext", nullable: false),
                    key = table.Column<string>(type: "citext", nullable: false),
                    content_type = table.Column<string>(type: "citext", nullable: false),
                    image = table.Column<byte[]>(type: "bytea", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_pictures", x => new { x.competition_id, x.slot });
                    table.CheckConstraint("competition_pictures_slot", "slot in ('banner', 'frame')");
                    table.ForeignKey(
                        name: "FK_competition_pictures_competitions_competition_id",
                        column: x => x.competition_id,
                        principalSchema: "assessment",
                        principalTable: "competitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "competition_themes",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "citext", nullable: false),
                    rules_text = table.Column<string>(type: "citext", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_themes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "competition_theme_pictures",
                schema: "assessment",
                columns: table => new
                {
                    theme_id = table.Column<int>(type: "integer", nullable: false),
                    slot = table.Column<string>(type: "citext", nullable: false),
                    key = table.Column<string>(type: "citext", nullable: false),
                    content_type = table.Column<string>(type: "citext", nullable: false),
                    image = table.Column<byte[]>(type: "bytea", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_theme_pictures", x => new { x.theme_id, x.slot });
                    table.CheckConstraint("competition_theme_pictures_slot", "slot in ('banner', 'frame')");
                    table.ForeignKey(
                        name: "FK_competition_theme_pictures_competition_themes_theme_id",
                        column: x => x.theme_id,
                        principalSchema: "assessment",
                        principalTable: "competition_themes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "competition_themes_name",
                schema: "assessment",
                table: "competition_themes",
                column: "name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "competition_pictures",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "competition_theme_pictures",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "competition_themes",
                schema: "assessment");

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
