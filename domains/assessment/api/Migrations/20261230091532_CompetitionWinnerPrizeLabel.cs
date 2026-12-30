using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class CompetitionWinnerPrizeLabel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "prize_label",
                schema: "assessment",
                table: "competition_winners",
                type: "citext",
                nullable: false,
                defaultValue: "");

            // Winners of a Grand quiz drawn before this column: their prize as the quiz names it now.
            migrationBuilder.Sql(
                """
                update assessment.competition_winners w set prize_label = coalesce(c.prizes -> (w.prize - 1) ->> 'label', '')
                from assessment.competitions c where c.id = w.competition_id and c.kind = 'grand'
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "prize_label",
                schema: "assessment",
                table: "competition_winners");
        }
    }
}
