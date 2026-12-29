using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class RemoveStudentAttendancePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A connected AI app asks with its owner's own access, so this permission is not needed (issue 535).
            migrationBuilder.Sql(
                """
                delete from access.user_permissions where permission = 'student-attendance:connect:all';
                delete from access.role_permissions where permission = 'student-attendance:connect:all';
                delete from access.permissions where name = 'student-attendance:connect:all';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values ('student-attendance:connect:all', 'Ask about student attendance in a connected AI app');
                insert into access.role_permissions (roleid, permission) values (1, 'student-attendance:connect:all');
                """);
        }
    }
}
