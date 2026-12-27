using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.ManageList;

// Slice: GET /classes/{class_id}/mcq/manage -> a class's quizzes, drafts and deactivated included, newest first, for a member who may manage them. Contract: spec/api.yaml.
// PHP: routes/mcq_admin.php route_mcq_manage_list (:76), McqModel getAllByClassId (:501). Order: caller (401), the class active (404 "Class not found"), mcqs:manage on the class
// (403 "You do not have permission to manage MCQs for this class": the class teacher, a current class admin student, a super admin), then the page.
// Optional q (not in PHP): only the quizzes whose name or topic contains it, without regard to case, counted and paged the same way; the class code itself lists all (SearchText).
// page = max(1, (int) page); pageSize = min(50, max(1, (int) pageSize)), default 20. Per quiz the counts are all questions and the DISTINCT members who answered; link only once published.
// source (issue 373, last field): "standard" for a copy of a standard MCQ (mcq_code set), else "copied" for a copy of another class's quiz (copied_from set), else "own". A copy between classes made before the column existed is "own".
// A quiz row is read from the table by class id and carries no answer text, so a student can never be shown anything by this route (it is refused before any read).

internal static class ManageListSlice
{
    internal sealed record Item(
        int Id, string Code, string Name, string? Topic, int ClassId, string? CreatedAt, string? PublishedAt, string? DeactivatedAt, int RestrictToClass, int QuestionCount, int SubmittedCount, string? Link, string Source);

    internal sealed record Body(int Total, long Page, int PageSize, bool HasNext, IReadOnlyList<Item> Items);

    private sealed record Row(
        int Id, string? Code, string? Name, string? Topic, int ClassId, DateTimeOffset CreatedAt, DateTimeOffset? PublishedAt, DateTimeOffset? DeactivatedAt, int RestrictToClass, int QuestionCount, int SubmittedCount, string Source);

    public static IEndpointRouteBuilder MapManageList(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/classes/{class_id}/mcq/manage", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    /// <summary>
    /// What the optional <c>q</c> asks to find in a quiz's name or topic; null lists every quiz: no text, or the class's own code (every quiz here is that class's).
    /// PostgreSQL text cannot hold a NUL, so one is dropped.
    /// </summary>
    internal static string? SearchText(string? raw, string classCode)
    {
        var text = PhpText.Trim((raw ?? string.Empty).Replace("\0", string.Empty, StringComparison.Ordinal));
        return text.Length == 0 || string.Equals(text, classCode, StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    private static async Task<IResult> HandleAsync(string class_id, HttpContext context, NpgsqlDataSource source, Permissions permissions, IConfiguration configuration, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var classId = PhpValue.IntOfText(class_id);
        var activeClass = await ManageAccess.ActiveClassAsync(source, classId, ct);
        if (activeClass is null)
        {
            return ManageAccess.ClassNotFound();
        }

        if (!await ManageAccess.CanAsync(permissions, caller, "mcqs:manage", classId, ct))
        {
            return ManageAccess.NotPermitted();
        }

        var paging = Paging.From(context, maxSize: 50);
        var search = SearchText(context.Request.Query["q"], activeClass.Code);
        var total = (await source.ListAsync(
            $"""
                select count(*)::int as "Value" from assessment.spot_quizzes q
                where q.class_id = {classId}
                  and ({search}::text is null or strpos(lower(coalesce(q.name::text, '')), lower({search}::text)) > 0 or strpos(lower(coalesce(q.topic::text, '')), lower({search}::text)) > 0)
                """,
            row => row.Int("Value"),
            ct)).Single();
        var rows = await source.ListAsync(
            $"""
                select q.id as "Id", q.code::text as "Code", q.name::text as "Name", q.topic::text as "Topic", q.class_id as "ClassId", q.created_at as "CreatedAt",
                       q.published_at as "PublishedAt", q.deactivated_at as "DeactivatedAt", q.restrict_to_class::int as "RestrictToClass",
                       (select count(*) from assessment.spot_quiz_questions qq where qq.spot_quiz_id = q.id)::int as "QuestionCount",
                       (select count(distinct r.token) from assessment.spot_quiz_responses r where r.spot_quiz_id = q.id)::int as "SubmittedCount",
                       case when q.mcq_code is not null then 'standard' when q.copied_from is not null then 'copied' else 'own' end as "Source"
                from assessment.spot_quizzes q
                where q.class_id = {classId}
                  and ({search}::text is null or strpos(lower(coalesce(q.name::text, '')), lower({search}::text)) > 0 or strpos(lower(coalesce(q.topic::text, '')), lower({search}::text)) > 0)
                order by q.id desc
                limit {paging.PageSize} offset {paging.Offset}
                """,
            row => new Row(
                row.Int("Id"), row.TextOrNull("Code"), row.TextOrNull("Name"), row.TextOrNull("Topic"), row.Int("ClassId"), row.Instant("CreatedAt"), row.InstantOrNull("PublishedAt"),
                row.InstantOrNull("DeactivatedAt"), row.Int("RestrictToClass"), row.Int("QuestionCount"), row.Int("SubmittedCount"), row.Text("Source")),
            ct);
        var hasNext = (decimal)(paging.Page - 1) * paging.PageSize + rows.Count < total;
        var items = rows.Select(r => ToItem(r, configuration)).ToList();
        return Results.Json(new Body(total, paging.Page, paging.PageSize, hasNext, items), AssessmentJson.Answers.ManageList);
    }

    private static Item ToItem(Row r, IConfiguration configuration) =>
        new(r.Id, r.Code ?? string.Empty, r.Name ?? string.Empty, QuizResult.TextOrNull(r.Topic), r.ClassId, QuizAccess.Stamp(r.CreatedAt), QuizAccess.Stamp(r.PublishedAt),
            QuizAccess.Stamp(r.DeactivatedAt), r.RestrictToClass, r.QuestionCount, r.SubmittedCount, ManageAccess.Link(configuration, r.Code, r.PublishedAt), r.Source);
}
