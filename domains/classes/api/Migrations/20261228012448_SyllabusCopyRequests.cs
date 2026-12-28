using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Classes.Api.Migrations
{
    /// <inheritdoc />
    public partial class SyllabusCopyRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "syllabus_copy_requests",
                schema: "classes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    class_id = table.Column<int>(type: "integer", nullable: false),
                    syllabus_id = table.Column<int>(type: "integer", nullable: false),
                    subject_name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                    copies = table.Column<int>(type: "integer", nullable: false),
                    note = table.Column<string>(type: "citext", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "citext", maxLength: 9, nullable: false, defaultValue: "open"),
                    requested_by = table.Column<int>(type: "integer", nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    closed_by = table.Column<int>(type: "integer", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closing_note = table.Column<string>(type: "citext", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_syllabus_copy_requests", x => x.id);
                    table.CheckConstraint("ck_syllabus_copy_requests_closing_note_length", "char_length(\"closing_note\") <= 500");
                    table.CheckConstraint("ck_syllabus_copy_requests_copies", "copies between 1 and 500");
                    table.CheckConstraint("ck_syllabus_copy_requests_note_length", "char_length(\"note\") <= 500");
                    table.CheckConstraint("ck_syllabus_copy_requests_status", "status in ('open', 'fulfilled', 'declined', 'cancelled')");
                    table.CheckConstraint("ck_syllabus_copy_requests_status_length", "char_length(\"status\") <= 9");
                    table.CheckConstraint("ck_syllabus_copy_requests_subject_name_length", "char_length(\"subject_name\") <= 150");
                });

            migrationBuilder.CreateIndex(
                name: "idx_syllabus_copy_requests_class",
                schema: "classes",
                table: "syllabus_copy_requests",
                column: "class_id");

            migrationBuilder.CreateIndex(
                name: "uq_syllabus_copy_requests_open",
                schema: "classes",
                table: "syllabus_copy_requests",
                columns: new[] { "class_id", "syllabus_id" },
                unique: true,
                filter: "status = 'open'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "syllabus_copy_requests",
                schema: "classes");
        }
    }
}
