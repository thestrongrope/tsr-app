using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMadeReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "made_reports",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: true),
                    shared = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_made_reports", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "made_report_versions",
                schema: "platform",
                columns: table => new
                {
                    made_report_id = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "citext", maxLength: 80, nullable: false),
                    definition = table.Column<string>(type: "jsonb", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_made_report_versions", x => new { x.made_report_id, x.version });
                    table.CheckConstraint("ck_made_report_versions_title_length", "char_length(\"title\") <= 80");
                    table.ForeignKey(
                        name: "FK_made_report_versions_made_reports_made_report_id",
                        column: x => x.made_report_id,
                        principalSchema: "platform",
                        principalTable: "made_reports",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_made_report_versions_changed_by",
                schema: "platform",
                table: "made_report_versions",
                column: "changed_by");

            migrationBuilder.CreateIndex(
                name: "idx_made_reports_user",
                schema: "platform",
                table: "made_reports",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "made_report_versions",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "made_reports",
                schema: "platform");
        }
    }
}
