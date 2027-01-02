using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    /// <inheritdoc />
    public partial class McqAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mcq_assignments",
                schema: "assessment",
                columns: table => new
                {
                    set_id = table.Column<int>(type: "integer", nullable: false),
                    language = table.Column<string>(type: "citext", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    assigned_by = table.Column<int>(type: "integer", nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mcq_assignments", x => new { x.set_id, x.language });
                    table.CheckConstraint("mcq_assignments_language", "language in ('ur', 'gu')");
                    table.ForeignKey(
                        name: "FK_mcq_assignments_mcq_sets_set_id",
                        column: x => x.set_id,
                        principalSchema: "assessment",
                        principalTable: "mcq_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_mcq_assignments_token",
                schema: "assessment",
                table: "mcq_assignments",
                column: "token");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mcq_assignments",
                schema: "assessment");
        }
    }
}
