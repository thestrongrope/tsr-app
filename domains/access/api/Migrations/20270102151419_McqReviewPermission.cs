using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class McqReviewPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The super admin role holds it; anybody else gets it by name (issue 648, MCQT-R18).
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values ('standard-mcqs:review:all', 'Review the standard MCQs assigned to them');
                insert into access.role_permissions (roleid, permission) values (1, 'standard-mcqs:review:all');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                delete from access.user_permissions where permission = 'standard-mcqs:review:all';
                delete from access.role_permissions where permission = 'standard-mcqs:review:all';
                delete from access.permissions where name = 'standard-mcqs:review:all';
                """);
        }
    }
}
