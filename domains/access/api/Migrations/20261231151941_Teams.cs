using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class Teams : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "teams",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                    gender = table.Column<int>(type: "integer", nullable: false),
                    parent_id = table.Column<int>(type: "integer", nullable: true),
                    created_by = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    closed_by = table.Column<int>(type: "integer", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teams", x => x.id);
                    table.CheckConstraint("ck_teams_gender", "gender in (1, 2)");
                    table.CheckConstraint("ck_teams_name_filled", "name <> ''");
                    table.CheckConstraint("ck_teams_name_length", "char_length(\"name\") <= 100");
                    table.ForeignKey(
                        name: "FK_teams_teams_parent_id",
                        column: x => x.parent_id,
                        principalSchema: "access",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "team_changes",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: true),
                    change = table.Column<string>(type: "citext", maxLength: 20, nullable: false),
                    old_value = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                    new_value = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                    changed_by = table.Column<int>(type: "integer", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_changes", x => x.id);
                    table.CheckConstraint("ck_team_changes_change", "change in ('created', 'renamed', 'parent_changed', 'gender_changed', 'closed', 'member_added', 'position_changed', 'member_removed')");
                    table.CheckConstraint("ck_team_changes_change_length", "char_length(\"change\") <= 20");
                    table.CheckConstraint("ck_team_changes_new_value_length", "char_length(\"new_value\") <= 100");
                    table.CheckConstraint("ck_team_changes_old_value_length", "char_length(\"old_value\") <= 100");
                    table.ForeignKey(
                        name: "FK_team_changes_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "access",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "team_members",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<string>(type: "citext", maxLength: 20, nullable: false),
                    added_by = table.Column<int>(type: "integer", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    ended_by = table.Column<int>(type: "integer", nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_members", x => x.id);
                    table.CheckConstraint("ck_team_members_position", "position in ('coordinator', 'data_administrator', 'member')");
                    table.CheckConstraint("ck_team_members_position_length", "char_length(\"position\") <= 20");
                    table.ForeignKey(
                        name: "FK_team_members_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "access",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "idx_team_changes_team",
                schema: "access",
                table: "team_changes",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "idx_team_changes_token",
                schema: "access",
                table: "team_changes",
                column: "token");

            migrationBuilder.CreateIndex(
                name: "idx_team_members_team",
                schema: "access",
                table: "team_members",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "idx_team_members_token",
                schema: "access",
                table: "team_members",
                column: "token");

            migrationBuilder.CreateIndex(
                name: "uq_team_members_live",
                schema: "access",
                table: "team_members",
                columns: new[] { "team_id", "token" },
                unique: true,
                filter: "ended_at is null");

            migrationBuilder.CreateIndex(
                name: "IX_teams_parent_id",
                schema: "access",
                table: "teams",
                column: "parent_id");

            // Teams release 1 (issue 200): one permission in three reaches, the super admin role holds all of it, and a membership (ended or live) is a record the extra-student link cannot move.
            migrationBuilder.Sql(
                """
                insert into access.permissions (name, description) values
                  ('teams:manage:all', 'Define teams and their members, gents and ladies'),
                  ('teams:manage:gents', 'Define the gents teams and their members'),
                  ('teams:manage:ladies', 'Define the ladies teams and their members');
                insert into access.role_permissions (roleid, permission) values (1, 'teams:manage:all');
                create or replace view access.v_link_blockers as
                select token, null::int as user_id, 'class_access_rules.token'::citext as source from access.class_access_rules
                union all
                select null::int, user_id, 'user_permissions.user_id'::citext from access.user_permissions
                union all
                select token, null::int, 'team_members.token'::citext from access.team_members;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The view first: it reads team_members.
            migrationBuilder.Sql(
                """
                create or replace view access.v_link_blockers as
                select token, null::int as user_id, 'class_access_rules.token'::citext as source from access.class_access_rules
                union all
                select null::int, user_id, 'user_permissions.user_id'::citext from access.user_permissions;
                delete from access.user_permissions where permission in ('teams:manage:all', 'teams:manage:gents', 'teams:manage:ladies');
                delete from access.role_permissions where permission in ('teams:manage:all', 'teams:manage:gents', 'teams:manage:ladies');
                delete from access.permissions where name in ('teams:manage:all', 'teams:manage:gents', 'teams:manage:ladies');
                """);

            migrationBuilder.DropTable(
                name: "team_changes",
                schema: "access");

            migrationBuilder.DropTable(
                name: "team_members",
                schema: "access");

            migrationBuilder.DropTable(
                name: "teams",
                schema: "access");
        }
    }
}
