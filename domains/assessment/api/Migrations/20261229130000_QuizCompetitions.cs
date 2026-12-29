using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class QuizCompetitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "competitions",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    kind = table.Column<string>(type: "citext", nullable: false),
                    title = table.Column<string>(type: "citext", nullable: false),
                    series = table.Column<string>(type: "citext", nullable: false),
                    banner_url = table.Column<string>(type: "citext", nullable: true),
                    winners_frame_url = table.Column<string>(type: "citext", nullable: true),
                    colors = table.Column<string>(type: "jsonb", nullable: false),
                    registration_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    leaves_home_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    passing_percent = table.Column<int>(type: "integer", nullable: false),
                    prizes = table.Column<string>(type: "jsonb", nullable: false),
                    excluded_countries = table.Column<string[]>(type: "text[]", nullable: false),
                    minimum_episodes = table.Column<int>(type: "integer", nullable: true),
                    state = table.Column<string>(type: "citext", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competitions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "competition_episodes",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    competition_id = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_episodes", x => x.id);
                    table.ForeignKey(
                        name: "FK_competition_episodes_competitions_competition_id",
                        column: x => x.competition_id,
                        principalSchema: "assessment",
                        principalTable: "competitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "competition_questions",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    episode_id = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    text = table.Column<string>(type: "citext", nullable: false),
                    options = table.Column<string>(type: "jsonb", nullable: false),
                    correct_option = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_questions", x => x.id);
                    table.ForeignKey(
                        name: "FK_competition_questions_competition_episodes_episode_id",
                        column: x => x.episode_id,
                        principalSchema: "assessment",
                        principalTable: "competition_episodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "competition_episodes_number",
                schema: "assessment",
                table: "competition_episodes",
                columns: new[] { "competition_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "competition_questions_position",
                schema: "assessment",
                table: "competition_questions",
                columns: new[] { "episode_id", "position" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "competition_questions",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "competition_episodes",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "competitions",
                schema: "assessment");
        }
    }
}
