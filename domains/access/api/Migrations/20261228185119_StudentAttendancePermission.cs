using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class StudentAttendancePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The super admin holds it by role; everyone else gets it by name.
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values ('student-attendance:connect:all', 'Ask about student attendance in a connected AI app');
                insert into access.role_permissions (roleid, permission) values (1, 'student-attendance:connect:all');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.user_permissions where permission = 'student-attendance:connect:all';
                delete from access.role_permissions where permission = 'student-attendance:connect:all';
                delete from access.permissions where name = 'student-attendance:connect:all';
                """);
        }
    }
}
