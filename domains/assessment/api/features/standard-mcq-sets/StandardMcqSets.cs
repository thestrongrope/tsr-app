using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqSets;

// Slice: GET /standard-mcqs/sets?level=&topic=&subject=&q=&language=&state=&assignee= -> the lessons of the MCQ page with the state of each language and who has its translations to check, the levels, and every topic with its subjects (for the filters). Contract: spec/api.yaml.
// Order: standard-mcqs:update (401; 403, or 404 for a reviewer), then the list. A lesson's headings are those of its English text, else the Roman Urdu one, else the Gujarati one; the filters match those.
// q matches the code, the headings, names and question texts of any language, without case. A level or assignee that is no number is no filter.
// state (missing, draft, look_again, in_use) is that of the text in language; without a language it filters nothing. assignee is the member who has it to check, in language or in any. At most 5000 lessons. Reads only.

internal static class StandardMcqSetsSlice
{
    private const int MaxRows = 5000;

    internal sealed record McqListItem(
        int Id, string Code, int[] Levels, string Topic, string Subject, string Lesson, string Name, int QuestionCount, string? En, string? Ur, string? Gu,
        McqReviewer? UrAssignee, McqReviewer? GuAssignee, bool UrByAi, bool GuByAi);

    /// <summary>What the list is narrowed to; an empty text or 0 narrows nothing.</summary>
    private sealed record Filter(int Level, string Topic, string Subject, string Search, string Language, string State, int Assignee);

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

        var sets = await ListAsync(source, FilterOf(context.Request.Query), ct);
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

    private static Filter FilterOf(IQueryCollection query)
    {
        _ = int.TryParse(query["level"], out var level);
        _ = int.TryParse(query["assignee"], out var assignee);
        var language = McqLanguage.Of(query["language"].ToString())?.Id ?? string.Empty;
        return new Filter(
            level, Cleaned(query["topic"].ToString()), Cleaned(query["subject"].ToString()), Cleaned(query["q"].ToString()), language, Cleaned(query["state"].ToString()), assignee);
    }

    // PostgreSQL takes no null character in a text.
    private static string Cleaned(string filter) => filter.Trim().Replace("\0", string.Empty, StringComparison.Ordinal);

    private static Task<List<McqListItem>> ListAsync(NpgsqlDataSource source, Filter f, CancellationToken ct) => source.ListAsync(
        $"""
        select s.id as "Id", s.code_tail::text as "Code", s.levels as "Levels", h.topic::text as "Topic", h.subject::text as "Subject", h.lesson::text as "Lesson", h.name::text as "Name",
               jsonb_array_length(h.questions) as "QuestionCount", en.state::text as "En", ur.state::text as "Ur", gu.state::text as "Gu",
               ua.token as "UrToken", coalesce(nullif(um.name::text, ''), 'Member ' || ua.token) as "UrName",
               ga.token as "GuToken", coalesce(nullif(gm.name::text, ''), 'Member ' || ga.token) as "GuName",
               coalesce(ur.by_ai, false) as "UrByAi", coalesce(gu.by_ai, false) as "GuByAi"
        from assessment.mcq_sets s
        join lateral (select * from assessment.mcq_texts t where t.set_id = s.id order by array_position(array['en', 'ur', 'gu'], t.language::text) limit 1) h on true
        left join assessment.mcq_texts en on en.set_id = s.id and en.language = 'en'
        left join assessment.mcq_texts ur on ur.set_id = s.id and ur.language = 'ur'
        left join assessment.mcq_texts gu on gu.set_id = s.id and gu.language = 'gu'
        left join assessment.mcq_assignments ua on ua.set_id = s.id and ua.language = 'ur'
        left join membership.v_members um on um.token = ua.token
        left join assessment.mcq_assignments ga on ga.set_id = s.id and ga.language = 'gu'
        left join membership.v_members gm on gm.token = ga.token
        where ({f.Level} = 0 or {f.Level} = any(s.levels))
          and ({f.Topic} = '' or h.topic = {f.Topic}::citext)
          and ({f.Subject} = '' or h.subject = {f.Subject}::citext)
          and ({f.Language} = '' or {f.State} = ''
               or coalesce((select t.state::text from assessment.mcq_texts t where t.set_id = s.id and t.language = {f.Language}::citext), 'missing') = {f.State})
          and ({f.Assignee} = 0 or exists (
                select 1 from assessment.mcq_assignments a where a.set_id = s.id and a.token = {f.Assignee} and ({f.Language} = '' or a.language = {f.Language}::citext)))
          and ({f.Search} = '' or strpos(lower(s.code_tail::text), lower({f.Search})) > 0 or exists (
                select 1 from assessment.mcq_texts t
                where t.set_id = s.id
                  and (strpos(lower(concat_ws(' ', t.code::text, t.topic::text, t.subject::text, t.lesson::text, t.name::text)), lower({f.Search})) > 0
                       or exists (select 1 from jsonb_array_elements(t.questions) e, jsonb_each_text(e.value) v where strpos(lower(v.value), lower({f.Search})) > 0))))
        order by rtrim(s.code_tail::text) collate "geo_ci_ai", s.sort_order
        limit {MaxRows}
        """,
        row => new McqListItem(
            row.Int("Id"), row.Text("Code"), row.IntArray("Levels"), row.Text("Topic"), row.Text("Subject"), row.Text("Lesson"), row.Text("Name"), row.Int("QuestionCount"),
            row.TextOrNull("En"), row.TextOrNull("Ur"), row.TextOrNull("Gu"), AssigneeOf(row, "UrToken", "UrName"), AssigneeOf(row, "GuToken", "GuName"), row.Bool("UrByAi"), row.Bool("GuByAi")),
        ct);

    // Both columns are read on every row: DbRow checks the row's shape on the first.
    private static McqReviewer? AssigneeOf(DbRow row, string token, string name)
    {
        var assignee = row.IntOrNull(token);
        var label = row.TextOrNull(name);
        return assignee is { } found ? new McqReviewer(found, label!) : null;
    }
}
