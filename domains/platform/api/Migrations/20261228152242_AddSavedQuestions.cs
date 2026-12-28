using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddSavedQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "app",
                schema: "platform",
                table: "made_reports",
                type: "citext",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "short_name",
                schema: "platform",
                table: "made_reports",
                type: "citext",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "report_questions",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    app = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                    definition = table.Column<string>(type: "jsonb", nullable: false),
                    search = table.Column<string>(type: "citext", nullable: true),
                    from_date = table.Column<DateOnly>(type: "date", nullable: true),
                    to_date = table.Column<DateOnly>(type: "date", nullable: true),
                    first_asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_asked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    times = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_questions", x => x.id);
                    table.CheckConstraint("ck_report_questions_app_length", "char_length(\"app\") <= 50");
                });

            migrationBuilder.CreateIndex(
                name: "uq_made_reports_shared_short_name",
                schema: "platform",
                table: "made_reports",
                column: "short_name",
                unique: true,
                filter: "shared");

            migrationBuilder.CreateIndex(
                name: "uq_made_reports_user_short_name",
                schema: "platform",
                table: "made_reports",
                columns: new[] { "user_id", "short_name" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_made_reports_app_length",
                schema: "platform",
                table: "made_reports",
                sql: "char_length(\"app\") <= 50");

            migrationBuilder.AddCheckConstraint(
                name: "ck_made_reports_short_name_length",
                schema: "platform",
                table: "made_reports",
                sql: "char_length(\"short_name\") <= 40");

            migrationBuilder.CreateIndex(
                name: "idx_report_questions_user",
                schema: "platform",
                table: "report_questions",
                columns: new[] { "user_id", "last_asked_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_questions",
                schema: "platform");

            migrationBuilder.DropIndex(
                name: "uq_made_reports_shared_short_name",
                schema: "platform",
                table: "made_reports");

            migrationBuilder.DropIndex(
                name: "uq_made_reports_user_short_name",
                schema: "platform",
                table: "made_reports");

            migrationBuilder.DropCheckConstraint(
                name: "ck_made_reports_app_length",
                schema: "platform",
                table: "made_reports");

            migrationBuilder.DropCheckConstraint(
                name: "ck_made_reports_short_name_length",
                schema: "platform",
                table: "made_reports");

            migrationBuilder.DropColumn(
                name: "app",
                schema: "platform",
                table: "made_reports");

            migrationBuilder.DropColumn(
                name: "short_name",
                schema: "platform",
                table: "made_reports");
        }
    }
}
