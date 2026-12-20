using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class TeacherEnrolTaughtPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values ('class-students:enrol:taught', 'Add and remove students in taught classes of the open levels');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("delete from access.permissions where name = 'class-students:enrol:taught';");
        }
    }
}
