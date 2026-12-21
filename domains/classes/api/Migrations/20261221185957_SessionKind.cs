using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Classes.Api.Migrations
{
    /// <inheritdoc />
    public partial class SessionKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "session_kind",
                schema: "classes",
                table: "class_sessions",
                type: "citext",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_class_sessions_session_kind_length",
                schema: "classes",
                table: "class_sessions",
                sql: "char_length(\"session_kind\") <= 10");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_class_sessions_session_kind_length",
                schema: "classes",
                table: "class_sessions");

            migrationBuilder.DropColumn(
                name: "session_kind",
                schema: "classes",
                table: "class_sessions");
        }
    }
}
