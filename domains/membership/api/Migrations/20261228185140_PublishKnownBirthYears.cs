using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Membership.Api.Migrations
{
    /// <inheritdoc />
    public partial class PublishKnownBirthYears : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // For classes (student attendance in a connected AI app): one row for a member number, the latest year any class request or profile of it gives, so that the youngest counts.
            migrationBuilder.Sql(
                """
                create view membership.v_known_birth_years as
                select y.token, max(y.birth_year) as birth_year
                from (
                    select r.token, r.birth_year from membership.class_registrations r
                    union all
                    select u.token, p.birth_year from identity.v_users u join membership.member_profiles p on p.user_id = u.id
                ) y
                where y.birth_year between 1900 and extract(year from now() at time zone 'UTC')
                group by y.token;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                drop view membership.v_known_birth_years;
                """);
        }
    }
}
