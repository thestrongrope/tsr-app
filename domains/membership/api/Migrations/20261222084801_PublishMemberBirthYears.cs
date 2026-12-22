using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Membership.Api.Migrations
{
    // Published for classes (the roster shows an extra student's year of birth, issue 410): a view of its own, so the readers of v_members do not see it.
    /// <inheritdoc />
    public partial class PublishMemberBirthYears : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create view membership.v_member_birth_years as
                select u.token, p.birth_year
                from identity.v_users u
                join membership.member_profiles p on p.user_id = u.id
                where p.birth_year is not null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view membership.v_member_birth_years;");
        }
    }
}
