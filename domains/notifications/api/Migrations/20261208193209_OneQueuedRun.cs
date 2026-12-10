using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Notifications.Api.Migrations
{
    /// <inheritdoc />
    public partial class OneQueuedRun : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "uq_notifier_runs_one_queued",
                schema: "notifications",
                table: "notifier_runs",
                column: "status",
                unique: true,
                filter: "status = 'queued'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_notifier_runs_one_queued",
                schema: "notifications",
                table: "notifier_runs");
        }
    }
}
