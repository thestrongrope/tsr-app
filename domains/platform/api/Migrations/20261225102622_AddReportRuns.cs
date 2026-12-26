using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReportRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "report_runs",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    report_key = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<string>(type: "citext", maxLength: 10, nullable: false),
                    gender = table.Column<int>(type: "integer", nullable: false),
                    level = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                    searched = table.Column<bool>(type: "boolean", nullable: false),
                    rows = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_runs", x => x.id);
                    table.CheckConstraint("ck_report_runs_kind_length", "char_length(\"kind\") <= 10");
                    table.CheckConstraint("ck_report_runs_level_length", "char_length(\"level\") <= 100");
                    table.CheckConstraint("ck_report_runs_report_key_length", "char_length(\"report_key\") <= 100");
                });

            migrationBuilder.CreateIndex(
                name: "idx_report_runs_user",
                schema: "platform",
                table: "report_runs",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_runs",
                schema: "platform");
        }
    }
}
