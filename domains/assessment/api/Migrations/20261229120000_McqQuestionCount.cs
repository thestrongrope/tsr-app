using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    // The MCQ lookup of classes leaves out a standard MCQ without questions where the class MCQ page does: v_standard_mcqs gains question_count, appended after the existing columns.
    /// <inheritdoc />
    [DbContext(typeof(AssessmentContext))]
    [Migration("20261229120000_McqQuestionCount")]
    public sealed class McqQuestionCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create or replace view assessment.v_standard_mcqs as
                select m.code, m.level_id, m.language_id, m.topic, m.subject, m.lesson, m.name, m.sort_order,
                       (select count(*) from assessment.standard_mcq_questions q where q.mcq_code = m.code)::int as question_count
                from assessment.standard_mcqs m
                where m.deleted_at is null;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view assessment.v_standard_mcqs;");
            migrationBuilder.Sql(
                """
                create view assessment.v_standard_mcqs as
                select m.code, m.level_id, m.language_id, m.topic, m.subject, m.lesson, m.name, m.sort_order
                from assessment.standard_mcqs m
                where m.deleted_at is null;
                """);
        }
    }
}
