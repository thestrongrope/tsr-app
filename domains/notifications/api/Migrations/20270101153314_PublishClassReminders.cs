using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Notifications.Api.Migrations
{
    /// <inheritdoc />
    public partial class PublishClassReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The reminders of a class and of its weekly times, published for classes, which says what a change of a class would stop (rule 2 of domains/CLAUDE.md).
            // active is what the schedule worker still sends: it pages status 'active' only.
            migrationBuilder.Sql(
                """
                create view notifications.v_class_reminders as
                select id, class_id, class_schedule_id, kind, status = 'active' as active
                from notifications.class_scheduled_notifications
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view notifications.v_class_reminders");
        }
    }
}
