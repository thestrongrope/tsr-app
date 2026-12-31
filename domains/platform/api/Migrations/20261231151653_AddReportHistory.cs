using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReportHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "report_history",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    report_key = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                    gender = table.Column<short>(type: "smallint", nullable: false),
                    level = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                    country = table.Column<string>(type: "citext", maxLength: 255, nullable: true),
                    city = table.Column<string>(type: "citext", maxLength: 255, nullable: true),
                    search = table.Column<string>(type: "citext", nullable: true),
                    from_date = table.Column<DateOnly>(type: "date", nullable: true),
                    to_date = table.Column<DateOnly>(type: "date", nullable: true),
                    dates_chosen = table.Column<bool>(type: "boolean", nullable: false),
                    rows = table.Column<int>(type: "integer", nullable: false),
                    app = table.Column<string>(type: "citext", maxLength: 50, nullable: true),
                    ran_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_history", x => x.id);
                    table.CheckConstraint("ck_report_history_app_length", "char_length(\"app\") <= 50");
                    table.CheckConstraint("ck_report_history_city_length", "char_length(\"city\") <= 255");
                    table.CheckConstraint("ck_report_history_country_length", "char_length(\"country\") <= 255");
                    table.CheckConstraint("ck_report_history_level_length", "char_length(\"level\") <= 100");
                    table.CheckConstraint("ck_report_history_report_key_length", "char_length(\"report_key\") <= 100");
                });

            migrationBuilder.CreateIndex(
                name: "idx_report_history_user",
                schema: "platform",
                table: "report_history",
                columns: new[] { "user_id", "report_key", "ran_at" },
                descending: new[] { false, false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_history",
                schema: "platform");
        }
    }
}
