using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Membership.Api.Migrations
{
    // Published for assessment (the quiz competition statistics list a member's age range and language): two columns added at the END of v_members, so every reader keeps working.
    // A view is a contract, change one with its readers.
    /// <inheritdoc />
    public partial class PublishMemberAgeRangeLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create or replace view membership.v_members as
                select u.token, u.id as user_id, p.name, p.mobile, p.gender, p.city, p.state, p.country, p.zip, p.age_range, p.language
                from identity.v_users u
                left join membership.member_profiles p on p.user_id = u.id;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create or replace view membership.v_members as
                select u.token, u.id as user_id, p.name, p.mobile, p.gender, p.city, p.state, p.country, p.zip
                from identity.v_users u
                left join membership.member_profiles p on p.user_id = u.id;
                """);
        }
    }
}
