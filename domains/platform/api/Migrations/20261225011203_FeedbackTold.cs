using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Platform.Api.Migrations
{
    /// <inheritdoc />
    public partial class FeedbackTold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "told_at",
                schema: "platform",
                table: "feedback",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "told_note",
                schema: "platform",
                table: "feedback",
                type: "citext",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_feedback_told_note_length",
                schema: "platform",
                table: "feedback",
                sql: "char_length(\"told_note\") <= 500");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_feedback_told_note_length",
                schema: "platform",
                table: "feedback");

            migrationBuilder.DropColumn(
                name: "told_at",
                schema: "platform",
                table: "feedback");

            migrationBuilder.DropColumn(
                name: "told_note",
                schema: "platform",
                table: "feedback");
        }
    }
}
