using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqTextHistory;

// Slice: GET /standard-mcqs/sets/{id}/texts/{language}/history -> who saved and approved it and when, each with the text before, newest first (MCQT-R14). Contract: spec/api.yaml.
// Order: standard-mcqs:update, or standard-mcqs:review for what is assigned to the caller (401, 403; else 404), the lesson and the language (404). The name comes from membership.v_members ("Member <token>" without one). At most the newest 100 entries.

internal static class StandardMcqTextHistorySlice
{
    private const int MaxEntries = 100;

    internal sealed record Entry(DateTimeOffset At, string By, string Action, McqBefore? Before);

    internal sealed record Body(IReadOnlyList<Entry> History);

    public static IEndpointRouteBuilder MapStandardMcqTextHistory(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/standard-mcqs/sets/{id}/texts/{language}/history", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, string language, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (rights, refusal) = await McqAccess.ReviewGuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var of = McqLanguage.Of(language);
        if (of is null || !int.TryParse(id, CultureInfo.InvariantCulture, out var setId) || !await ExistsAsync(source, setId, ct) || !await MayAsync(source, rights!, setId, of.Id, ct))
        {
            return McqStore.NotFound();
        }

        var entries = await source.ListAsync(
            $"""
            select h.at as "At", coalesce(nullif(m.name::text, ''), 'Member ' || h.by_token) as "By", h.action::text as "Action", h.before::text as "Before"
            from assessment.mcq_text_history h
            left join membership.v_members m on m.token = h.by_token
            where h.set_id = {setId} and h.language = {of.Id}::citext
            order by h.id desc
            limit {MaxEntries}
            """,
            row =>
            {
                var at = row.Instant("At");
                var by = row.Text("By");
                var action = row.Text("Action");
                var before = row.TextOrNull("Before");
                return new Entry(at, by, action, before is null ? null : JsonSerializer.Deserialize(before, AssessmentJson.Answers.McqBefore));
            },
            ct);
        return Results.Json(new Body(entries), AssessmentJson.Answers.StandardMcqHistory);
    }

    // A transaction of its own, closed before the entries are read: no path holds two connections.
    private static async Task<bool> MayAsync(NpgsqlDataSource source, McqRights rights, int setId, string language, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        return await McqAccess.MayAsync(tx, rights, setId, language, ct);
    }

    private static async Task<bool> ExistsAsync(NpgsqlDataSource source, int setId, CancellationToken ct) =>
        await source.ScalarAsync<int>($"select id from assessment.mcq_sets where id = {setId}", ct) is not null;
}
