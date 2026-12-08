using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    // Published for assessment (the quiz competition statistics name a member's language): the languages PHP's reference_list offers, those not soft deleted.
    // A view is a contract, change one with its readers.
    /// <inheritdoc />
    public partial class PublishLanguages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create view platform.v_languages as
                select id, name from platform.languages where deleted_at is null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view platform.v_languages;");
        }
    }
}
