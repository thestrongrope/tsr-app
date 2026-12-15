using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.MePendingForms;

// Slice: GET /me/pending-forms -> {items[{classId, code, levelName, formsPending}]}: for Home, the classes the caller teaches or is class admin of that have conduction forms not filed in the last 15 days
// (domain/PendingForms.cs, the rule of the coordinators' pending report; today is not counted). Only classes with something pending are listed; a caller with none gets an empty list. Contract: spec/api.yaml. New in the C# API, no PHP route.
// Guards: signed in (401); the classes are the caller's own (access scopes: taught or MCQ-flagged) and each one must allow sessions:create (the permission of the conduction form); no validation (no input).

internal static class MePendingFormsSlice
{
    private const int MaxClasses = 50;

    internal sealed record Item(int ClassId, string Code, string LevelName, int FormsPending);

    internal sealed record Answer(IReadOnlyList<Item> Items);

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
            return Results.Json(new Answer([]), ClassesJson.Answers.MePendingForms);
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var pending = await PendingForms.RecentAsync(db, [.. ids], today, ct);
        var classes = await ReportClasses.ForIdsAsync(db, [.. pending.Keys], ct);
        var items = classes.Select(c => new Item(c.Id, c.Code, c.Level, pending[c.Id])).ToList();
        return Results.Json(new Answer(items), ClassesJson.Answers.MePendingForms);
    }
}
