using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    // The MCQ page, release 1 (issue 648): four tables, and today's standard MCQs moved into them. Only adds.
    /// <inheritdoc />
    public partial class McqPage : Migration
    {
        // Today's standard MCQs moved into the page's tables (issue 648). The rows in use keep their text; only the one correction
        // below changes a code. Each statement does nothing on an empty database.
        private static readonly string[] MoveIn =
        [
            // A Roman Urdu MCQ that has an English code and no English version gets its UR- code, and so does every class copy of it.
            """
            with recode as (
                select distinct q.code::text as old_code, 'UR-' || substr(q.code::text, 4) as new_code
                from assessment.standard_mcqs q
                where q.language_id = 2 and q.code::text ilike 'EN-%' and q.deleted_at is null
                  and not exists (select 1 from assessment.standard_mcqs e where e.code = q.code and e.language_id <> 2)
                  and not exists (select 1 from assessment.standard_mcqs u where u.code = ('UR-' || substr(q.code::text, 4))::citext)),
            copies as (
                update assessment.spot_quizzes s set mcq_code = r.new_code from recode r where s.mcq_code = r.old_code::citext),
            questions as (
                update assessment.standard_mcq_questions s set mcq_code = r.new_code from recode r where s.mcq_code = r.old_code::citext)
            update assessment.standard_mcqs s set code = r.new_code from recode r where s.code = r.old_code::citext
            """,
            // One set for each code without its language letters; its levels are every level the code stands on.
            """
            insert into assessment.mcq_sets (code_tail, levels, sort_order)
            select min(tail), array_agg(distinct level_id order by level_id), coalesce(min(sort_order), 0)
            from (select regexp_replace(code::text, '^(EN|UR|GU)-', '', 'i') as tail, level_id, sort_order
                  from assessment.standard_mcqs where deleted_at is null and language_id in (1, 2)) rows
            group by lower(tail)
            """,
            // The English and Roman Urdu texts, in use. Headings of the lowest level; a code's questions are stored once.
            """
            insert into assessment.mcq_texts (set_id, language, code, topic, subject, lesson, name, questions, state, version, by_ai)
            select s.id, case m.language_id when 1 then 'en' else 'ur' end, m.code, m.topic::text, m.subject::text, m.lesson::text, m.name::text,
                   coalesce((select jsonb_agg(jsonb_build_object(
                                 'question', q.question::text, 'answer', q.answer::text, 'option1', q.option1::text, 'option2', q.option2::text,
                                 'option3', q.option3::text, 'reason1', q.reason_option1::text, 'reason2', q.reason_option2::text,
                                 'reason3', q.reason_option3::text) order by q.id)
                             from assessment.standard_mcq_questions q where q.mcq_code = m.code), '[]'::jsonb),
                   'in_use', 1, false
            from (select distinct on (lower(code::text), language_id) *
                  from assessment.standard_mcqs where deleted_at is null and language_id in (1, 2)
                  order by lower(code::text), language_id, level_id, id) m
            join assessment.mcq_sets s on s.code_tail = regexp_replace(m.code::text, '^(EN|UR|GU)-', '', 'i')::citext
            """,
            // The Gujarati MCQs are copied to the archive, one document for each code, and stay in use.
            """
            insert into assessment.mcq_archive (code, level_id, headings, questions)
            select m.code, m.level_id, m.headings,
                   coalesce((select jsonb_agg(jsonb_build_object(
                                 'question', q.question::text, 'answer', q.answer::text, 'option1', q.option1::text, 'option2', q.option2::text,
                                 'option3', q.option3::text, 'reason1', q.reason_option1::text, 'reason2', q.reason_option2::text,
                                 'reason3', q.reason_option3::text) order by q.id)
                             from assessment.standard_mcq_questions q where q.mcq_code = m.code::citext), '[]'::jsonb)
            from (select min(code::text) as code, min(level_id) as level_id,
                         jsonb_agg(jsonb_build_object('level', level_id, 'topic', topic::text, 'subject', subject::text, 'lesson', lesson::text,
                                                      'name', name::text, 'sortOrder', sort_order) order by level_id, id) as headings
                  from assessment.standard_mcqs where deleted_at is null and language_id = 3
                  group by lower(code::text)) m
            """,
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mcq_sets",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code_tail = table.Column<string>(type: "citext", nullable: false),
                    levels = table.Column<int[]>(type: "integer[]", nullable: false),
                    sort_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mcq_sets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "mcq_archive",
                schema: "assessment",
                columns: table => new
                {
                    code = table.Column<string>(type: "citext", nullable: false),
                    level_id = table.Column<int>(type: "integer", nullable: false),
                    headings = table.Column<string>(type: "jsonb", nullable: false),
                    questions = table.Column<string>(type: "jsonb", nullable: false),
                    covers = table.Column<int>(type: "integer", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mcq_archive", x => x.code);
                    table.ForeignKey(
                        name: "FK_mcq_archive_mcq_sets_covers",
                        column: x => x.covers,
                        principalSchema: "assessment",
                        principalTable: "mcq_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "mcq_text_history",
                schema: "assessment",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    set_id = table.Column<int>(type: "integer", nullable: false),
                    language = table.Column<string>(type: "citext", nullable: false),
                    action = table.Column<string>(type: "citext", nullable: false),
                    by_token = table.Column<int>(type: "integer", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    before = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mcq_text_history", x => x.id);
                    table.ForeignKey(
                        name: "FK_mcq_text_history_mcq_sets_set_id",
                        column: x => x.set_id,
                        principalSchema: "assessment",
                        principalTable: "mcq_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "mcq_texts",
                schema: "assessment",
                columns: table => new
                {
                    set_id = table.Column<int>(type: "integer", nullable: false),
                    language = table.Column<string>(type: "citext", nullable: false),
                    code = table.Column<string>(type: "citext", nullable: false),
                    topic = table.Column<string>(type: "citext", nullable: false),
                    subject = table.Column<string>(type: "citext", nullable: false),
                    lesson = table.Column<string>(type: "citext", nullable: false),
                    name = table.Column<string>(type: "citext", nullable: false),
                    questions = table.Column<string>(type: "jsonb", nullable: false),
                    state = table.Column<string>(type: "citext", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    by_ai = table.Column<bool>(type: "boolean", nullable: false),
                    approved_by = table.Column<int>(type: "integer", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    assigned_to = table.Column<int>(type: "integer", nullable: true),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    english_version = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mcq_texts", x => new { x.set_id, x.language });
                    table.CheckConstraint("mcq_texts_language", "language in ('en', 'ur', 'gu')");
                    table.CheckConstraint("mcq_texts_state", "state in ('draft', 'in_use', 'look_again')");
                    table.ForeignKey(
                        name: "FK_mcq_texts_mcq_sets_set_id",
                        column: x => x.set_id,
                        principalSchema: "assessment",
                        principalTable: "mcq_sets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_mcq_archive_covers",
                schema: "assessment",
                table: "mcq_archive",
                column: "covers");

            migrationBuilder.CreateIndex(
                name: "mcq_sets_code_tail",
                schema: "assessment",
                table: "mcq_sets",
                column: "code_tail",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "idx_mcq_text_history_text",
                schema: "assessment",
                table: "mcq_text_history",
                columns: new[] { "set_id", "language" });

            foreach (var statement in MoveIn)
            {
                migrationBuilder.Sql(statement);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mcq_archive",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "mcq_text_history",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "mcq_texts",
                schema: "assessment");

            migrationBuilder.DropTable(
                name: "mcq_sets",
                schema: "assessment");
        }
    }
}
