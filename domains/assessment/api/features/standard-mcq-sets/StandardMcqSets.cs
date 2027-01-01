using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqSets;

// Slice: GET /standard-mcqs/sets?level=&topic=&subject=&q= -> the lessons of the MCQ page with the state of each language, the levels, and every topic with its subjects (for the filters). Contract: spec/api.yaml.
// Order: standard-mcqs:update (401, 403), then the list. A lesson's headings are those of its English text, else the Roman Urdu one, else the Gujarati one; the filters match those.
// q matches the code, the headings, names and question texts of any language, without case. A level that is no number is no filter. At most 5000 lessons. Reads only.

internal static class StandardMcqSetsSlice
{
    private const int MaxRows = 5000;

    internal sealed record McqListItem(int Id, string Code, int[] Levels, string Topic, string Subject, string Lesson, string Name, int QuestionCount, string? En, string? Ur, string? Gu);

    internal sealed record McqBook(string Topic, string Subject);

    internal sealed record Body(IReadOnlyList<McqLevels.Level> Levels, IReadOnlyList<McqBook> Books, IReadOnlyList<McqListItem> Sets);

    public static IEndpointRouteBuilder MapStandardMcqSets(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/standard-mcqs/sets", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var query = context.Request.Query;
        _ = int.TryParse(query["level"], out var level);
        var topic = Cleaned(query["topic"].ToString());
        var subject = Cleaned(query["subject"].ToString());
        var search = Cleaned(query["q"].ToString());
        var sets = await ListAsync(source, level, topic, subject, search, ct);
        var books = await source.ListAsync(
            $"""
            select distinct h.topic::text as "Topic", h.subject::text as "Subject"
            from (select distinct on (set_id) set_id, topic, subject from assessment.mcq_texts order by set_id, array_position(array['en', 'ur', 'gu'], language::text)) h
            order by 1, 2
            limit {MaxRows}
            """,
            row => new McqBook(row.Text("Topic"), row.Text("Subject")),
            ct);
        return Results.Json(new Body(McqLevels.All, books, sets), AssessmentJson.Answers.StandardMcqSets);
    }

    // PostgreSQL takes no null character in a text.
    private static string Cleaned(string filter) => filter.Trim().Replace("\0", string.Empty, StringComparison.Ordinal);

    private static Task<List<McqListItem>> ListAsync(NpgsqlDataSource source, int level, string topic, string subject, string search, CancellationToken ct) => source.ListAsync(
        $"""
        select s.id as "Id", s.code_tail::text as "Code", s.levels as "Levels", h.topic::text as "Topic", h.subject::text as "Subject", h.lesson::text as "Lesson", h.name::text as "Name",
               jsonb_array_length(h.questions) as "QuestionCount", en.state::text as "En", ur.state::text as "Ur", gu.state::text as "Gu"
        from assessment.mcq_sets s
        join lateral (select * from assessment.mcq_texts t where t.set_id = s.id order by array_position(array['en', 'ur', 'gu'], t.language::text) limit 1) h on true
        left join assessment.mcq_texts en on en.set_id = s.id and en.language = 'en'
        left join assessment.mcq_texts ur on ur.set_id = s.id and ur.language = 'ur'
        left join assessment.mcq_texts gu on gu.set_id = s.id and gu.language = 'gu'
        where ({level} = 0 or {level} = any(s.levels))
          and ({topic} = '' or h.topic = {topic}::citext)
          and ({subject} = '' or h.subject = {subject}::citext)
          and ({search} = '' or strpos(lower(s.code_tail::text), lower({search})) > 0 or exists (
                select 1 from assessment.mcq_texts t
                where t.set_id = s.id
                  and (strpos(lower(concat_ws(' ', t.code::text, t.topic::text, t.subject::text, t.lesson::text, t.name::text)), lower({search})) > 0
                       or exists (select 1 from jsonb_array_elements(t.questions) e, jsonb_each_text(e.value) v where strpos(lower(v.value), lower({search})) > 0))))
        order by rtrim(s.code_tail::text) collate "geo_ci_ai", s.sort_order
        limit {MaxRows}
        """,
        row => new McqListItem(
            row.Int("Id"), row.Text("Code"), row.IntArray("Levels"), row.Text("Topic"), row.Text("Subject"), row.Text("Lesson"), row.Text("Name"), row.Int("QuestionCount"),
            row.TextOrNull("En"), row.TextOrNull("Ur"), row.TextOrNull("Gu")),
        ct);
}
