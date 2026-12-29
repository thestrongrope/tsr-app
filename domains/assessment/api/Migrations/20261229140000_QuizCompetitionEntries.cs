using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class QuizCompetitionEntries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "announced_at",
                schema: "assessment",
                table: "competitions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "recent_winner_episodes",
                schema: "assessment",
                table: "competitions",
                type: "integer",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<string>(
                name: "rules_text",
                schema: "assessment",
                table: "competitions",
                type: "citext",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "competition_entries",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    episode_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    answers = table.Column<string>(type: "jsonb", nullable: false),
                    correct = table.Column<int>(type: "integer", nullable: false),
                    questions = table.Column<int>(type: "integer", nullable: false),
                    entered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_entries", x => x.id);
                    table.ForeignKey(
                        name: "FK_competition_entries_competition_episodes_episode_id",
                        column: x => x.episode_id,
                        principalSchema: "assessment",
                        principalTable: "competition_episodes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "competition_left_out",
                schema: "assessment",
                columns: table => new
                {
                    competition_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    left_out = table.Column<bool>(type: "boolean", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_left_out", x => new { x.competition_id, x.token });
                    table.ForeignKey(
                        name: "FK_competition_left_out_competitions_competition_id",
                        column: x => x.competition_id,
                        principalSchema: "assessment",
                        principalTable: "competitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "competition_winners",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    competition_id = table.Column<int>(type: "integer", nullable: false),
                    episode_id = table.Column<int>(type: "integer", nullable: true),
                    prize = table.Column<int>(type: "integer", nullable: false),
                    place = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "citext", nullable: false),
                    city = table.Column<string>(type: "citext", nullable: false),
                    drawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    drawn_by = table.Column<int>(type: "integer", nullable: false),
                    replaced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    replaced_by = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_competition_winners", x => x.id);
                    table.ForeignKey(
                        name: "FK_competition_winners_competitions_competition_id",
                        column: x => x.competition_id,
                        principalSchema: "assessment",
                        principalTable: "competitions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "competition_entries_member",
                schema: "assessment",
                table: "competition_entries",
                columns: new[] { "episode_id", "token" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_competition_winners_competition_id",
                schema: "assessment",
                table: "competition_winners",
                column: "competition_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "competition_entries",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "competition_left_out",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "competition_winners",
                schema: "assessment");

            migrationBuilder.DropColumn(
                name: "announced_at",
                schema: "assessment",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "recent_winner_episodes",
                schema: "assessment",
                table: "competitions");

            migrationBuilder.DropColumn(
                name: "rules_text",
                schema: "assessment",
                table: "competitions");
        }
    }
}
