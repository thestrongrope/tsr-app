using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.MyMcqReviews;

// Slice: GET /me/mcq-reviews -> {toCheck, toDraft, items: [{setId, language, code, subject, lesson, name, state}]}: the MCQs assigned to the caller that still want them (MCQT-R19, R20). Contract: spec/api.yaml.
// Order: sign-in (401). Without standard-mcqs:review the answer is empty. state is draft or look_again (to be checked), or missing (waits for a draft); a text in use that nobody has to look at again is left out.
// Headings are those of the lesson's English text, else the Roman Urdu one, else the Gujarati one. Reads only.

internal static class MyMcqReviewsSlice
{
    private const int MaxRows = 5000;
    private const string Missing = "missing";

    internal sealed record McqReviewItem(int SetId, string Language, string Code, string Subject, string Lesson, string Name, string State);

    internal sealed record Body(int ToCheck, int ToDraft, IReadOnlyList<McqReviewItem> Items);

    public static IEndpointRouteBuilder MapMyMcqReviews(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/me/mcq-reviews", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var items = await McqAccess.IsReviewerAsync(permissions, caller, ct) ? await ItemsAsync(source, caller.Token, ct) : [];
        var toDraft = items.Count(i => i.State == Missing);
        return Results.Json(new Body(items.Count - toDraft, toDraft, items), AssessmentJson.Answers.MyMcqReviews);
    }

    private static Task<List<McqReviewItem>> ItemsAsync(NpgsqlDataSource source, int token, CancellationToken ct) => source.ListAsync(
        $"""
        select a.set_id as "SetId", a.language::text as "Language", s.code_tail::text as "Tail", t.code::text as "Code",
               h.subject::text as "Subject", h.lesson::text as "Lesson", h.name::text as "Name", coalesce(t.state::text, {Missing}) as "State"
        from assessment.mcq_assignments a
        join assessment.mcq_sets s on s.id = a.set_id
        join lateral (select * from assessment.mcq_texts e where e.set_id = s.id order by array_position(array['en', 'ur', 'gu'], e.language::text) limit 1) h on true
        left join assessment.mcq_texts t on t.set_id = a.set_id and t.language = a.language
        where a.token = {token} and coalesce(t.state::text, '') <> {McqStore.InUse}
        order by a.language, rtrim(s.code_tail::text) collate "geo_ci_ai", s.sort_order
        limit {MaxRows}
        """,
        row =>
        {
            var language = row.Text("Language");
            var tail = row.Text("Tail");
            return new McqReviewItem(
                row.Int("SetId"), language, row.TextOrNull("Code") ?? McqLanguage.Of(language)!.CodeOf(tail),
                row.Text("Subject"), row.Text("Lesson"), row.Text("Name"), row.Text("State"));
        },
        ct);
}
