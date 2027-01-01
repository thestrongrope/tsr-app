using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Access.Api.Migrations
{
    /// <inheritdoc />
    public partial class TeamRhythm : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_team_group_changes_change",
                schema: "access",
                table: "team_group_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_team_changes_change",
                schema: "access",
                table: "team_changes");

            migrationBuilder.AddColumn<string>(
                name: "rhythm",
                schema: "access",
                table: "teams",
                type: "citext",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rhythm_set_at",
                schema: "access",
                table: "teams",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "rhythm",
                schema: "access",
                table: "team_groups",
                type: "citext",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "rhythm_set_at",
                schema: "access",
                table: "team_groups",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_teams_rhythm",
                schema: "access",
                table: "teams",
                sql: "rhythm in ('weekly', 'fortnightly', 'monthly', 'when_needed', 'does_not_meet')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_teams_rhythm_length",
                schema: "access",
                table: "teams",
                sql: "char_length(\"rhythm\") <= 20");

            migrationBuilder.AddCheckConstraint(
                name: "ck_team_groups_rhythm",
                schema: "access",
                table: "team_groups",
                sql: "rhythm in ('weekly', 'fortnightly', 'monthly', 'when_needed', 'does_not_meet')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_team_groups_rhythm_length",
                schema: "access",
                table: "team_groups",
                sql: "char_length(\"rhythm\") <= 20");

            migrationBuilder.AddCheckConstraint(
                name: "ck_team_group_changes_change",
                schema: "access",
                table: "team_group_changes",
                sql: "change in ('created', 'renamed', 'team_added', 'team_removed', 'lead_set', 'lead_removed', 'closed', 'rhythm_changed')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_team_changes_change",
                schema: "access",
                table: "team_changes",
                sql: "change in ('created', 'renamed', 'gender_changed', 'closed', 'member_added', 'position_changed', 'member_removed', 'stand_in_set', 'stand_in_removed', 'rhythm_changed')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_teams_rhythm",
                schema: "access",
                table: "teams");

            migrationBuilder.DropCheckConstraint(
                name: "ck_teams_rhythm_length",
                schema: "access",
                table: "teams");

            migrationBuilder.DropCheckConstraint(
                name: "ck_team_groups_rhythm",
                schema: "access",
                table: "team_groups");

            migrationBuilder.DropCheckConstraint(
                name: "ck_team_groups_rhythm_length",
                schema: "access",
                table: "team_groups");

            migrationBuilder.DropCheckConstraint(
                name: "ck_team_group_changes_change",
                schema: "access",
                table: "team_group_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_team_changes_change",
                schema: "access",
                table: "team_changes");

            migrationBuilder.DropColumn(
                name: "rhythm",
                schema: "access",
                table: "teams");

            migrationBuilder.DropColumn(
                name: "rhythm_set_at",
                schema: "access",
                table: "teams");

            migrationBuilder.DropColumn(
                name: "rhythm",
                schema: "access",
                table: "team_groups");

            migrationBuilder.DropColumn(
                name: "rhythm_set_at",
                schema: "access",
                table: "team_groups");

            migrationBuilder.AddCheckConstraint(
                name: "ck_team_group_changes_change",
                schema: "access",
                table: "team_group_changes",
                sql: "change in ('created', 'renamed', 'team_added', 'team_removed', 'lead_set', 'lead_removed', 'closed')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_team_changes_change",
                schema: "access",
                table: "team_changes",
                sql: "change in ('created', 'renamed', 'gender_changed', 'closed', 'member_added', 'position_changed', 'member_removed', 'stand_in_set', 'stand_in_removed')");
        }
    }
}
