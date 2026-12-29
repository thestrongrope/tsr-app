using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class NameReportQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "days",
                schema: "platform",
                table: "report_questions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "short_name",
                schema: "platform",
                table: "report_questions",
                type: "citext",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_report_questions_user_short_name",
                schema: "platform",
                table: "report_questions",
                columns: new[] { "user_id", "short_name" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_questions_short_name_length",
                schema: "platform",
                table: "report_questions",
                sql: "char_length(\"short_name\") <= 40");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_report_questions_user_short_name",
                schema: "platform",
                table: "report_questions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_report_questions_short_name_length",
                schema: "platform",
                table: "report_questions");

            migrationBuilder.DropColumn(
                name: "days",
                schema: "platform",
                table: "report_questions");

            migrationBuilder.DropColumn(
                name: "short_name",
                schema: "platform",
                table: "report_questions");
        }
    }
}
