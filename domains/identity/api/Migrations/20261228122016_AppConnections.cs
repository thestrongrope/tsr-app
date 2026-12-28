using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Identity.Api.Migrations
{
    /// <inheritdoc />
    public partial class AppConnections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "app_connections",
                schema: "identity",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    app = table.Column<string>(type: "citext", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_connections", x => x.id);
                    table.CheckConstraint("ck_app_connections_app_length", "char_length(\"app\") <= 20");
                    table.ForeignKey(
                        name: "FK_app_connections_users_user_id",
                        column: x => x.user_id,
                        principalSchema: "identity",
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "app_connection_keys",
                schema: "identity",
                columns: table => new
                {
                    key_hash = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                    kind = table.Column<string>(type: "citext", maxLength: 10, nullable: false),
                    connection_id = table.Column<int>(type: "integer", nullable: true),
                    app = table.Column<string>(type: "citext", maxLength: 20, nullable: true),
                    redirect_uri = table.Column<string>(type: "citext", maxLength: 200, nullable: true),
                    state = table.Column<string>(type: "citext", maxLength: 1000, nullable: true),
                    code_challenge = table.Column<string>(type: "citext", maxLength: 64, nullable: true),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_app_connection_keys", x => x.key_hash);
                    table.CheckConstraint("ck_app_connection_keys_app_length", "char_length(\"app\") <= 20");
                    table.CheckConstraint("ck_app_connection_keys_code_challenge_length", "char_length(\"code_challenge\") <= 64");
                    table.CheckConstraint("ck_app_connection_keys_key_hash_length", "char_length(\"key_hash\") <= 64");
                    table.CheckConstraint("ck_app_connection_keys_kind", "kind in ('request', 'code', 'access', 'renewal')");
                    table.CheckConstraint("ck_app_connection_keys_kind_length", "char_length(\"kind\") <= 10");
                    table.CheckConstraint("ck_app_connection_keys_redirect_uri_length", "char_length(\"redirect_uri\") <= 200");
                    table.CheckConstraint("ck_app_connection_keys_state_length", "char_length(\"state\") <= 1000");
                    table.ForeignKey(
                        name: "FK_app_connection_keys_app_connections_connection_id",
                        column: x => x.connection_id,
                        principalSchema: "identity",
                        principalTable: "app_connections",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "idx_app_connection_keys_connection",
                schema: "identity",
                table: "app_connection_keys",
                column: "connection_id");

            migrationBuilder.CreateIndex(
                name: "idx_app_connection_keys_expires",
                schema: "identity",
                table: "app_connection_keys",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "idx_app_connections_user",
                schema: "identity",
                table: "app_connections",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "app_connection_keys",
                schema: "identity");

            migrationBuilder.DropTable(
                name: "app_connections",
                schema: "identity");
        }
    }
}
