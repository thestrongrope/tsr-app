using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Identity.Api.Migrations
{
    /// <inheritdoc />
    public partial class LongerConnectState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_app_connection_keys_state_length",
                schema: "identity",
                table: "app_connection_keys");

            migrationBuilder.AddCheckConstraint(
                name: "ck_app_connection_keys_state_length",
                schema: "identity",
                table: "app_connection_keys",
                sql: "char_length(\"state\") <= 8000");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_app_connection_keys_state_length",
                schema: "identity",
                table: "app_connection_keys");

            migrationBuilder.AddCheckConstraint(
                name: "ck_app_connection_keys_state_length",
                schema: "identity",
                table: "app_connection_keys",
                sql: "char_length(\"state\") <= 1000");
        }
    }
}
