using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Classes.Api.Migrations
{
    // Publishes the removals as classes.v_removals (issue 391): the Registrations page's "removed from a class" list reads the joined date, the removal date and the reason.
    // A view of its own, not more columns on v_enrolments: the reason is free text that the other readers of that view must not receive. Its one reader is membership
    // (hosts/api/tests/RemovalsViewReaderTests.cs). removed_by and notes are not published. Views only: no table changes. A view is a contract: add columns last, never remove one.
    /// <inheritdoc />
    [DbContext(typeof(ClassesContext))]
    [Migration("20261226000000_RemovalsView")]
    public sealed class RemovalsView : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create view classes.v_removals as
                select id, class_id, token_no, joined_on, removed_at, removed_reason
                from classes.class_students
                where removed_at is not null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view classes.v_removals;");
        }
    }
}
