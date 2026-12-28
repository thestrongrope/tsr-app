using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class ShareOnlySavedReportsPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The permission is for sharing only now; the gents and ladies admins (3 and 4) get it by name, as needed.
            migrationBuilder.Sql(
                """
                delete from access.role_permissions where permission = 'saved-reports:create:all' and roleid in (3, 4);
                update access.permissions set description = 'Share reports with everyone who may open reports' where name = 'saved-reports:create:all';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                update access.permissions set description = 'Make and share reports' where name = 'saved-reports:create:all';
                insert into access.role_permissions (roleid, permission) values (3, 'saved-reports:create:all'), (4, 'saved-reports:create:all');
                """);
        }
    }
}
