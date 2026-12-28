using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class SavedReportsCreatePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values ('saved-reports:create:all', 'Make and share reports');
                insert into access.role_permissions (roleid, permission) values (1, 'saved-reports:create:all'), (3, 'saved-reports:create:all'), (4, 'saved-reports:create:all');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.user_permissions where permission = 'saved-reports:create:all';
                delete from access.role_permissions where permission = 'saved-reports:create:all';
                delete from access.permissions where name = 'saved-reports:create:all';
                """);
        }
    }
}
