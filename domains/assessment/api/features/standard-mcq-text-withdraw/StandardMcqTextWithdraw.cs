using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqTextWithdraw;

// Slice: POST /standard-mcqs/sets/{id}/texts/{language}/withdraw {version} -> {version, state: "draft"}: takes the text out of use (MCQT-R22). Contract: spec/api.yaml.
// Order: standard-mcqs:update (401, 403), body (413, 422), the lesson and the language (404), the lock 5001 (409), the text (404), the version the person read (409),
// in use (409 "This MCQ is not in use."; a draft edited after it was put in use still is). One transaction: the rows of that code and language leave the tables in use,
// with their questions unless another language has the code; deleted rows, class copies, the other languages and mcq_archive are not touched. The history gets who and when,
// and one assessment.standard_mcqs_updated is written for each level that lost a row.

internal static class StandardMcqTextWithdrawSlice
{
    internal sealed record Input(int? Version);

    internal sealed record Body(int Version, string State);

    public static IEndpointRouteBuilder MapStandardMcqTextWithdraw(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/standard-mcqs/sets/{id}/texts/{language}/withdraw", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, string language, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqWithdrawInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var of = McqLanguage.Of(language);
        if (of is null || !int.TryParse(id, CultureInfo.InvariantCulture, out var setId))
        {
            return McqStore.NotFound();
        }

        await using var tx = await source.BeginAsync(ct);
        if (!await AssessmentLocks.TryTakeAsync(tx, AssessmentLocks.StandardMcqUpdate, ct))
        {
            return McqStore.Busy();
        }

        var set = await McqStore.LockSetAsync(tx, setId, ct);
        var text = set is null ? null : (await McqStore.TextsAsync(tx, setId, ct)).SingleOrDefault(t => t.Language == of.Id);
        if (set is null || text is null)
        {
            return McqStore.NotFound();
        }

        if (input!.Version != text.Version)
        {
            return McqStore.Stale();
        }

        if (!await McqStore.IsInUseAsync(tx, text.Code, of, ct))
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "This MCQ is not in use.");
        }

        var levels = await TakeOutAsync(tx, text.Code, of, ct);
        await tx.ExecuteAsync($"update assessment.mcq_texts set state = {McqStore.Draft} where set_id = {set.Id} and language = {of.Id}::citext", ct);
        await McqStore.HistoryAsync(tx, set.Id, of.Id, "withdrawn", text, caller!.Token, clock.GetUtcNow(), ct);
        await McqStore.AnnounceAsync(tx, of, levels, clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new Body(text.Version, McqStore.Draft), AssessmentJson.Answers.StandardMcqWithdrawn);
    }

    // The levels that lost a row. Questions hang on the code alone, so they stay while a row of another language has it.
    private static async Task<IReadOnlyList<int>> TakeOutAsync(DbTx tx, string code, McqLanguage language, CancellationToken ct)
    {
        var levels = await tx.ListAsync(
            $"""
            delete from assessment.standard_mcqs where code = {code}::citext and language_id = {language.LanguageId} and deleted_at is null
            returning level_id as "LevelId"
            """,
            row => row.Int("LevelId"),
            ct);
        await tx.ExecuteAsync(
            $"""
            delete from assessment.standard_mcq_questions where mcq_code = {code}::citext and deleted_at is null
              and not exists (select 1 from assessment.standard_mcqs m where m.code = {code}::citext and m.deleted_at is null)
            """,
            ct);
        return [.. levels.Distinct().Order()];
    }
}
