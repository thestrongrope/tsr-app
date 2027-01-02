using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqSet;

// Slice: GET /standard-mcqs/sets/{id} -> one lesson with its texts (English, Roman Urdu, Gujarati; only those written). Contract: spec/api.yaml.
// inUse: classes are offered the text, which may be an older wording than the draft shown. faults: what keeps a translation out of use (domain/McqCheck.cs).
// Order: standard-mcqs:update or standard-mcqs:review (401, 403), the lesson (404 "Standard MCQ not found"). A reviewer gets the English text and the languages assigned to them, and 404 for a lesson of which nothing is. Reads only.

internal static class StandardMcqSetSlice
{
    internal sealed record Text(
        string Language, string Code, string Topic, string Subject, string Lesson, string Name, IReadOnlyList<McqQuestion> Questions, string State, int Version, bool InUse, IReadOnlyList<string> Faults, bool ByAi);

    internal sealed record Body(int Id, string Code, int[] Levels, IReadOnlyList<Text> Texts);

    public static IEndpointRouteBuilder MapStandardMcqSet(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/standard-mcqs/sets/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (rights, refusal) = await McqAccess.ReviewGuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var setId))
        {
            return McqStore.NotFound();
        }

        // One transaction, so a save in between cannot mix two states of the lesson.
        await using var tx = await source.BeginAsync(ct);
        var set = await McqStore.LockSetAsync(tx, setId, ct);
        var assigned = rights!.Editor ? null : await McqAccess.AssignedAsync(tx, setId, rights.Caller.Token, ct);
        if (set is null || assigned is { Count: 0 })
        {
            return McqStore.NotFound();
        }

        var texts = new List<Text>();
        var all = await McqStore.TextsAsync(tx, setId, ct);
        var english = all.SingleOrDefault(t => t.Language == McqLanguage.English);
        foreach (var t in all.Where(t => assigned is null || t.Language == McqLanguage.English || assigned.Contains(t.Language)))
        {
            var language = McqLanguage.Of(t.Language)!;
            var inUse = await McqStore.IsInUseAsync(tx, t.Code, language, ct);
            var faults = language.Id == McqLanguage.English ? [] : McqCheck.Faults(english, t.Content, await McqTerms.LoadAsync(tx, language, ct));
            var words = t.Content;
            texts.Add(new Text(t.Language, t.Code, words.Topic!, words.Subject!, words.Lesson!, words.Name!, words.Questions!, t.State, t.Version, inUse, faults, t.ByAi));
        }

        return Results.Json(new Body(set.Id, set.Code, set.Levels, texts), AssessmentJson.Answers.StandardMcqSet);
    }
}
