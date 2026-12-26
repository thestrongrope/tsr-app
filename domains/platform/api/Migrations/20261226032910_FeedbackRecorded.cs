using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class FeedbackRecorded : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_operational",
                schema: "platform",
                table: "feedback",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "recorded_by",
                schema: "platform",
                table: "feedback",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "uq_feedback_recorder_client",
                schema: "platform",
                table: "feedback",
                columns: new[] { "recorded_by", "client_id" },
                unique: true,
                filter: "recorded_by is not null");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_feedback_recorder_client",
                schema: "platform",
                table: "feedback");

            migrationBuilder.DropColumn(
                name: "is_operational",
                schema: "platform",
                table: "feedback");

            migrationBuilder.DropColumn(
                name: "recorded_by",
                schema: "platform",
                table: "feedback");
        }
    }
}
