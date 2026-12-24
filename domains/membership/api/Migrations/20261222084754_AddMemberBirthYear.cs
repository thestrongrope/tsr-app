using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Membership.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMemberBirthYear : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "birth_year",
                schema: "membership",
                table: "member_profiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_member_profiles_birth_year",
                schema: "membership",
                table: "member_profiles",
                sql: "birth_year between 1900 and 2100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_member_profiles_birth_year",
                schema: "membership",
                table: "member_profiles");

            migrationBuilder.DropColumn(
                name: "birth_year",
                schema: "membership",
                table: "member_profiles");
        }
    }
}
