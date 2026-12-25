using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddReportMessages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "report_messages",
                schema: "platform",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    teacher_token = table.Column<int>(type: "integer", nullable: false),
                    class_id = table.Column<int>(type: "integer", nullable: false),
                    report_key = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_report_messages", x => x.id);
                    table.CheckConstraint("ck_report_messages_report_key_length", "char_length(\"report_key\") <= 100");
                });

            migrationBuilder.CreateIndex(
                name: "idx_report_messages_class",
                schema: "platform",
                table: "report_messages",
                columns: new[] { "class_id", "report_key", "created_at" });

            migrationBuilder.CreateIndex(
                name: "idx_report_messages_teacher",
                schema: "platform",
                table: "report_messages",
                column: "teacher_token");

            migrationBuilder.CreateIndex(
                name: "idx_report_messages_user",
                schema: "platform",
                table: "report_messages",
                columns: new[] { "user_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "report_messages",
                schema: "platform");
        }
    }
}
