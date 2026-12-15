using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.MePendingForms;

// Slice: GET /me/pending-forms -> {items[{classId, code, levelName, formsPending}], mcqs[{classId, code, quizId, name, notAttempted}]}: for Home, the classes the caller teaches or is class admin of that have conduction forms not filed in the last 15 days
// (domain/PendingForms.cs, the rule of the coordinators' pending report; today is not counted), and the MCQs of those classes published in the last 7 days that some current students have not attempted (domain/PendingMcqs.cs, newest first, at most 50).
// Only what is pending is listed; a caller with none gets empty lists. Contract: spec/api.yaml. New in the C# API, no PHP route.
// Guards: signed in (401); the classes are the caller's own (access scopes: taught or MCQ-flagged) and each one must allow sessions:create (the permission of the conduction form); no validation (no input).

internal static class MePendingFormsSlice
{
    private const int MaxClasses = 50;

    internal sealed record Item(int ClassId, string Code, string LevelName, int FormsPending);

    internal sealed record McqItem(int ClassId, string Code, int QuizId, string Name, int NotAttempted);

    internal sealed record Answer(IReadOnlyList<Item> Items, IReadOnlyList<McqItem> Mcqs);

    public static IEndpointRouteBuilder MapMePendingForms(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/me/pending-forms", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var own = (await permissions.ForUserAsync(caller, ct)).Scopes.Own.Take(MaxClasses);
        var ids = new List<int>();
        foreach (var id in own)
        {
            if (await permissions.CanAsync(caller, "sessions:create", AccessTarget.ForClass(id), ct))
            {
                ids.Add(id);
            }
        }

        if (ids.Count == 0)
        {
            return Results.Json(new Answer([], []), ClassesJson.Answers.MePendingForms);
        }

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var pending = await PendingForms.RecentAsync(db, [.. ids], today, ct);
        var classes = await ReportClasses.ForIdsAsync(db, [.. pending.Keys], ct);
        var items = classes.Select(c => new Item(c.Id, c.Code, c.Level, pending[c.Id])).ToList();
        var mcqs = (await PendingMcqs.RecentAsync(db, [.. ids], today, now, ct)).Select(m => new McqItem(m.ClassId, m.Code, m.QuizId, m.Name, m.NotAttempted)).ToList();
        return Results.Json(new Answer(items, mcqs), ClassesJson.Answers.MePendingForms);
    }
}
