using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class SyllabusCopiesPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values
                  ('syllabus-copies:request:taught', 'Ask for syllabus hard copies for the classes the member teaches'),
                  ('syllabus-copies:manage:all', 'Fulfil or decline syllabus hard copy requests of every class'),
                  ('syllabus-copies:manage:assigned', 'Fulfil or decline syllabus hard copy requests of the assigned classes');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.user_permissions where permission in ('syllabus-copies:manage:all', 'syllabus-copies:manage:assigned');
                delete from access.permissions where name in ('syllabus-copies:request:taught', 'syllabus-copies:manage:all', 'syllabus-copies:manage:assigned');
                """);
        }
    }
}
