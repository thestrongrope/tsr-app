using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class FeedbackReleasedVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "released_version",
                schema: "platform",
                table: "feedback",
                type: "citext",
                maxLength: 14,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_feedback_released_version_length",
                schema: "platform",
                table: "feedback",
                sql: "char_length(\"released_version\") <= 14");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_feedback_released_version_length",
                schema: "platform",
                table: "feedback");

            migrationBuilder.DropColumn(
                name: "released_version",
                schema: "platform",
                table: "feedback");
        }
    }
}
