using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqSetCreate;

// Slice: POST /standard-mcqs/sets {code, levels, topic, subject, lesson, name, questions} -> 201 {id}: a new lesson with its English text, a draft. Contract: spec/api.yaml.
// Order: standard-mcqs:update (401, 403), body (413, 422), the code, the levels and the text (422), the code still free (409 "A lesson with this code already exists").
// The code's language letters are the server's: whatever was typed before them is replaced by EN-. One transaction: the lesson, its text and the history.

internal static class StandardMcqSetCreateSlice
{
    internal sealed record Input(string? Code, IReadOnlyList<int>? Levels, string? Topic, string? Subject, string? Lesson, string? Name, IReadOnlyList<McqQuestion>? Questions);

    internal sealed record Body(int Id);

    public static IEndpointRouteBuilder MapStandardMcqSetCreate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/standard-mcqs/sets", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqCreateInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var tail = McqLanguage.TailOf((input!.Code ?? string.Empty).Trim());
        int[] levels = [.. (input.Levels ?? []).Distinct().Order()];
        var content = new McqContent(input.Topic, input.Subject, input.Lesson, input.Name, input.Questions).Cleaned();
        if (Fault(tail, levels, content) is { } fault)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, fault);
        }

        await using var tx = await source.BeginAsync(ct);
        var set = await McqStore.InsertSetAsync(tx, tail, levels, ct);
        if (set is null)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "A lesson with this code already exists");
        }

        var english = McqLanguage.Of(McqLanguage.English)!;
        await McqStore.SaveDraftAsync(tx, set, english, null, content, caller!.Token, clock.GetUtcNow(), ct);
        await tx.CommitAsync(ct);
        return Results.Json(new Body(set.Id), AssessmentJson.Answers.StandardMcqSetCreate, contentType: null, statusCode: StatusCodes.Status201Created);
    }

    private static string? Fault(string tail, int[] levels, McqContent content)
    {
        if (McqField.Required("code", tail, McqField.Code - 3) is { } code)
        {
            return code;
        }

        return levels.Length == 0 || !levels.All(McqLevels.Known) ? "Choose at least one level" : content.Fault();
    }
}
