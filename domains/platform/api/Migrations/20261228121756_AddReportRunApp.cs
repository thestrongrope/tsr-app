using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReportRunApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "app",
                schema: "platform",
                table: "report_runs",
                type: "citext",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_report_runs_app_length",
                schema: "platform",
                table: "report_runs",
                sql: "char_length(\"app\") <= 50");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_report_runs_app_length",
                schema: "platform",
                table: "report_runs");

            migrationBuilder.DropColumn(
                name: "app",
                schema: "platform",
                table: "report_runs");
        }
    }
}
