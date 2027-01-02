using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Assessment.Api.Migrations
{
    // The agreed names of topics and subjects, and words beside them (issue 648, MCQT-R2). Filled once: the names the Roman Urdu MCQs have
    // beside their English ones (the most used where there are several), and the Gujarati topic names the class form knows (FormSubjects).
    /// <inheritdoc />
    public partial class McqTerms : Migration
    {
        private const string FromRomanUrdu =
            """
            insert into assessment.mcq_terms (language, kind, english, text, changed_by, changed_at)
            select 'ur', k.kind, k.english, mode() within group (order by k.text), 0, now()
            from assessment.mcq_texts en
            join assessment.mcq_texts ur on ur.set_id = en.set_id and ur.language = 'ur'
            cross join lateral (values ('topic', en.topic, ur.topic::text), ('subject', en.subject, ur.subject::text)) k(kind, english, text)
            where en.language = 'en' and k.english <> '' and k.text <> ''
            group by k.kind, k.english
            """;

        private const string FromTheClassForm =
            """
            insert into assessment.mcq_terms (language, kind, english, text, changed_by, changed_at) values
              ('gu', 'topic', 'Arabic', 'અરબી', 0, now()), ('gu', 'topic', 'Quran', 'કુરઆન', 0, now()),
              ('gu', 'topic', 'Aqaed', 'અકાએદ', 0, now()), ('gu', 'topic', 'Ahkam', 'એહકામ', 0, now())
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "mcq_terms",
                schema: "assessment",
                columns: table => new
                {
                    language = table.Column<string>(type: "citext", nullable: false),
                    kind = table.Column<string>(type: "citext", nullable: false),
                    english = table.Column<string>(type: "citext", nullable: false),
                    text = table.Column<string>(type: "citext", nullable: false),
                    changed_by = table.Column<int>(type: "integer", nullable: false),
                    changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_mcq_terms", x => new { x.language, x.kind, x.english });
                    table.CheckConstraint("mcq_terms_kind", "kind in ('topic', 'subject', 'word')");
                    table.CheckConstraint("mcq_terms_language", "language in ('ur', 'gu')");
                });

            migrationBuilder.Sql(FromRomanUrdu);
            migrationBuilder.Sql(FromTheClassForm);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mcq_terms",
                schema: "assessment");
        }
    }
}
