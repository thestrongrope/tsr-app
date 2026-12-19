using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    // Published for classes (the admin reports count standard MCQs only, issue 371): assessment.v_quizzes gains mcq_code, last; assessment.v_quiz_results gains deactivated_at and mcq_code, last.
    // mcq_code is set on a class's copy of a standard MCQ and null on any other quiz. The earlier columns are unchanged and in order. A view is a contract, change one with its readers.
    /// <inheritdoc />
    public partial class StandardMcqColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                create or replace view assessment.v_quizzes as
                select q.id as quiz_id, q.class_id, q.topic as topic, q.published_at,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       q.name, q.deactivated_at, q.mcq_code
                from assessment.spot_quizzes q;
                """);
            migrationBuilder.Sql(
                """
                create or replace view assessment.v_quiz_results as
                select q.class_id, r.token, q.id as quiz_id, q.published_at,
                       sum(r.is_correct)::int as correct,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       count(*)::int as answered,
                       min(r.created_at) as answered_at,
                       q.topic as topic,
                       q.deactivated_at, q.mcq_code
                from assessment.spot_quizzes q
                join assessment.spot_quiz_responses r on r.spot_quiz_id = q.id
                group by q.class_id, r.token, q.id, q.published_at, q.topic, q.deactivated_at, q.mcq_code;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("drop view assessment.v_quiz_results;");
            migrationBuilder.Sql(
                """
                create view assessment.v_quiz_results as
                select q.class_id, r.token, q.id as quiz_id, q.published_at,
                       sum(r.is_correct)::int as correct,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       count(*)::int as answered,
                       min(r.created_at) as answered_at,
                       q.topic as topic
                from assessment.spot_quizzes q
                join assessment.spot_quiz_responses r on r.spot_quiz_id = q.id
                group by q.class_id, r.token, q.id, q.published_at, q.topic;
                """);
            migrationBuilder.Sql("drop view assessment.v_quizzes;");
            migrationBuilder.Sql(
                """
                create view assessment.v_quizzes as
                select q.id as quiz_id, q.class_id, q.topic as topic, q.published_at,
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as max_marks,
                       q.name, q.deactivated_at
                from assessment.spot_quizzes q;
                """);
        }
    }
}
