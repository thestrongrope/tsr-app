using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class Meetings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "meetings",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    team_id = table.Column<int>(type: "integer", nullable: true),
                    group_id = table.Column<int>(type: "integer", nullable: true),
                    series = table.Column<Guid>(type: "uuid", nullable: true),
                    starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    timezone = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                    length_minutes = table.Column<int>(type: "integer", nullable: false),
                    place = table.Column<string>(type: "citext", maxLength: 200, nullable: true),
                    link = table.Column<string>(type: "citext", maxLength: 500, nullable: true),
                    agenda = table.Column<string>(type: "citext", maxLength: 4000, nullable: true),
                    led_by = table.Column<int>(type: "integer", nullable: true),
                    status = table.Column<string>(type: "citext", maxLength: 10, nullable: false),
                    cancel_reason = table.Column<string>(type: "citext", maxLength: 500, nullable: true),
                    minutes = table.Column<string>(type: "citext", maxLength: 20000, nullable: true),
                    created_by = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    recorded_by = table.Column<int>(type: "integer", nullable: true),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meetings", x => x.id);
                    table.CheckConstraint("ck_meetings_agenda_length", "char_length(\"agenda\") <= 4000");
                    table.CheckConstraint("ck_meetings_cancel_reason_length", "char_length(\"cancel_reason\") <= 500");
                    table.CheckConstraint("ck_meetings_length", "length_minutes between 5 and 720");
                    table.CheckConstraint("ck_meetings_link_length", "char_length(\"link\") <= 500");
                    table.CheckConstraint("ck_meetings_minutes_length", "char_length(\"minutes\") <= 20000");
                    table.CheckConstraint("ck_meetings_one_owner", "num_nonnulls(team_id, group_id) = 1");
                    table.CheckConstraint("ck_meetings_place_length", "char_length(\"place\") <= 200");
                    table.CheckConstraint("ck_meetings_status", "status in ('planned', 'held', 'cancelled')");
                    table.CheckConstraint("ck_meetings_status_length", "char_length(\"status\") <= 10");
                    table.CheckConstraint("ck_meetings_timezone_length", "char_length(\"timezone\") <= 64");
                    table.ForeignKey(
                        name: "FK_meetings_team_groups_group_id",
                        column: x => x.group_id,
                        principalSchema: "access",
                        principalTable: "team_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_meetings_teams_team_id",
                        column: x => x.team_id,
                        principalSchema: "access",
                        principalTable: "teams",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "meeting_changes",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    meeting_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: true),
                    change = table.Column<string>(type: "citext", maxLength: 20, nullable: false),
                    old_value = table.Column<string>(type: "citext", nullable: true),
                    new_value = table.Column<string>(type: "citext", nullable: true),
                    changed_by = table.Column<int>(type: "integer", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meeting_changes", x => x.id);
                    table.CheckConstraint("ck_meeting_changes_change_length", "char_length(\"change\") <= 20");
                    table.ForeignKey(
                        name: "FK_meeting_changes_meetings_meeting_id",
                        column: x => x.meeting_id,
                        principalSchema: "access",
                        principalTable: "meetings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "meeting_people",
                schema: "access",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    meeting_id = table.Column<int>(type: "integer", nullable: false),
                    token = table.Column<int>(type: "integer", nullable: false),
                    invited = table.Column<string>(type: "citext", maxLength: 10, nullable: false),
                    stands_in_for = table.Column<int[]>(type: "integer[]", nullable: false, defaultValueSql: "'{}'"),
                    mark = table.Column<string>(type: "citext", maxLength: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_meeting_people", x => x.id);
                    table.CheckConstraint("ck_meeting_people_invited", "invited in ('by_team', 'by_hand', 'uninvited', 'taken_off')");
                    table.CheckConstraint("ck_meeting_people_invited_length", "char_length(\"invited\") <= 10");
                    table.CheckConstraint("ck_meeting_people_mark", "mark in ('present', 'absent', 'excused')");
                    table.CheckConstraint("ck_meeting_people_mark_length", "char_length(\"mark\") <= 10");
                    table.ForeignKey(
                        name: "FK_meeting_people_meetings_meeting_id",
                        column: x => x.meeting_id,
                        principalSchema: "access",
                        principalTable: "meetings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "idx_meeting_changes_meeting",
                schema: "access",
                table: "meeting_changes",
                column: "meeting_id");

            migrationBuilder.CreateIndex(
                name: "idx_meeting_changes_token",
                schema: "access",
                table: "meeting_changes",
                column: "token");

            migrationBuilder.CreateIndex(
                name: "idx_meeting_people_token",
                schema: "access",
                table: "meeting_people",
                column: "token");

            migrationBuilder.CreateIndex(
                name: "uq_meeting_people_person",
                schema: "access",
                table: "meeting_people",
                columns: new[] { "meeting_id", "token" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_meetings_group",
                schema: "access",
                table: "meetings",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "idx_meetings_led_by",
                schema: "access",
                table: "meetings",
                column: "led_by");

            migrationBuilder.CreateIndex(
                name: "idx_meetings_series",
                schema: "access",
                table: "meetings",
                column: "series");

            migrationBuilder.CreateIndex(
                name: "idx_meetings_starts_at",
                schema: "access",
                table: "meetings",
                column: "starts_at");

            migrationBuilder.CreateIndex(
                name: "idx_meetings_team",
                schema: "access",
                table: "meetings",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "uq_meetings_group_start",
                schema: "access",
                table: "meetings",
                columns: new[] { "group_id", "starts_at" },
                unique: true,
                filter: "group_id is not null and status <> 'cancelled'");

            migrationBuilder.CreateIndex(
                name: "uq_meetings_team_start",
                schema: "access",
                table: "meetings",
                columns: new[] { "team_id", "starts_at" },
                unique: true,
                filter: "team_id is not null and status <> 'cancelled'");

            migrationBuilder.Sql(
                """
                create or replace view access.v_link_blockers as
                select token, null::int as user_id, 'class_access_rules.token'::citext as source from access.class_access_rules
                union all
                select null::int, user_id, 'user_permissions.user_id'::citext from access.user_permissions
                union all
                select token, null::int, 'team_members.token'::citext from access.team_members
                union all
                select lead_token, null::int, 'team_groups.lead_token'::citext from access.team_groups where lead_token is not null
                union all
                select token, null::int, 'team_group_changes.token'::citext from access.team_group_changes where token is not null
                union all
                select token, null::int, 'meeting_people.token'::citext from access.meeting_people
                union all
                select unnest(stands_in_for), null::int, 'meeting_people.stands_in_for'::citext from access.meeting_people
                union all
                select led_by, null::int, 'meetings.led_by'::citext from access.meetings where led_by is not null
                union all
                select token, null::int, 'meeting_changes.token'::citext from access.meeting_changes where token is not null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The view first: it reads the tables below.
            migrationBuilder.Sql(
                """
                create or replace view access.v_link_blockers as
                select token, null::int as user_id, 'class_access_rules.token'::citext as source from access.class_access_rules
                union all
                select null::int, user_id, 'user_permissions.user_id'::citext from access.user_permissions
                union all
                select token, null::int, 'team_members.token'::citext from access.team_members
                union all
                select lead_token, null::int, 'team_groups.lead_token'::citext from access.team_groups where lead_token is not null
                union all
                select token, null::int, 'team_group_changes.token'::citext from access.team_group_changes where token is not null;
                """);

            migrationBuilder.DropTable(
                name: "meeting_changes",
                schema: "access");

            migrationBuilder.DropTable(
                name: "meeting_people",
                schema: "access");

            migrationBuilder.DropTable(
                name: "meetings",
                schema: "access");
        }
    }
}
