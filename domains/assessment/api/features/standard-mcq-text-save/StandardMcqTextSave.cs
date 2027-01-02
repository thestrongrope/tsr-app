using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqTextSave;

// Slice: PUT /standard-mcqs/sets/{id}/texts/{language} {version, topic, subject, lesson, name, questions} -> {version, state: "draft"}: saves a draft of one language, whole. Contract: spec/api.yaml.
// version is the one the text was read with, 0 for a language not written yet. The code of a translation is made here.
// Order: standard-mcqs:update, or standard-mcqs:review for what is assigned to the caller (401, 403; else 404), body (413, 422), the text (422), the lesson and the language (404), the version (409). Nothing reaches a class before approving.
// A translation's topic and subject are those of the English text through the terms, whatever was typed (domain/McqTerms.cs).
// One transaction with the lesson's row locked: the text and the history.

internal static class StandardMcqTextSaveSlice
{
    internal sealed record Input(int? Version, string? Topic, string? Subject, string? Lesson, string? Name, IReadOnlyList<McqQuestion>? Questions);

    internal sealed record Body(int Version, string State);

    public static IEndpointRouteBuilder MapStandardMcqTextSave(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/standard-mcqs/sets/{id}/texts/{language}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, string language, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (rights, refusal) = await McqAccess.ReviewGuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqSaveInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var content = new McqContent(input!.Topic, input.Subject, input.Lesson, input.Name, input.Questions).Cleaned();
        if (content.Fault() is { } fault)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, fault);
        }

        var of = McqLanguage.Of(language);
        if (of is null || !int.TryParse(id, CultureInfo.InvariantCulture, out var setId))
        {
            return McqStore.NotFound();
        }

        await using var tx = await source.BeginAsync(ct);
        var set = await McqStore.LockSetAsync(tx, setId, ct);
        if (set is null || !await McqAccess.MayAsync(tx, rights!, setId, of.Id, ct))
        {
            return McqStore.NotFound();
        }

        var texts = await McqStore.TextsAsync(tx, setId, ct);
        var before = texts.SingleOrDefault(t => t.Language == of.Id);
        if (input.Version != (before?.Version ?? 0))
        {
            return McqStore.Stale();
        }

        var terms = await McqTerms.LoadAsync(tx, of, ct);
        content = terms.Apply(content, texts.SingleOrDefault(t => t.Language == McqLanguage.English)?.Content);
        var version = await McqStore.SaveDraftAsync(tx, set, of, before, content, rights!.Caller.Token, clock.GetUtcNow(), ct);
        await tx.CommitAsync(ct);
        return Results.Json(new Body(version, McqStore.Draft), AssessmentJson.Answers.StandardMcqTextState);
    }
}
