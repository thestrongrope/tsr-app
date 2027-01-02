using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqTextApprove;

// Slice: POST /standard-mcqs/sets/{id}/texts/{language}/approve {version} -> {version, state: "in_use"}: puts the text in use, that is, copies it into the tables every class and report reads. Contract: spec/api.yaml.
// Order: standard-mcqs:update, or standard-mcqs:review for what is assigned to the caller (401, 403; else 404), body (413, 422), the lesson and the language (404), the lock 5001 (409 "An update is already running. Try again in a minute."),
// the text (404), the version the person read (409), at least one question, each with its right answer (422), for a translation the checks against the English and the terms (422, domain/McqCheck.cs), no old Gujarati MCQ of the same code still in use (409). Deleted rows of the tables in use are left as they are. One transaction: the rows of that code and language become one row for each level of the lesson (a row that is there keeps its id,
// so a list an app holds open still finds it), its questions are replaced, and the history and the event are written.
// English with other words than classes have marks its translations in use look_again (MCQT-R13). A class's copy is its own rows and is not touched (MCQT-R6).
// Event assessment.standard_mcqs_updated {languageId, levelId, quizzes: 1}, one per level.

internal static class StandardMcqTextApproveSlice
{
    internal sealed record Input(int? Version);

    internal sealed record Body(int Version, string State);

    public static IEndpointRouteBuilder MapStandardMcqTextApprove(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/standard-mcqs/sets/{id}/texts/{language}/approve", HandleAsync).RequireMember(createsMember: true);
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

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqApproveInput, ct);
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

        // Asked after the lesson's lock, as saving does: an MCQ given to somebody else while this waited is not this reviewer's.
        if (!await McqAccess.MayAsync(tx, rights!, setId, of.Id, ct))
        {
            return McqStore.NotFound();
        }

        var texts = set is null ? [] : await McqStore.TextsAsync(tx, setId, ct);
        var text = texts.SingleOrDefault(t => t.Language == of.Id);
        if (set is null || text is null)
        {
            return McqStore.NotFound();
        }

        if (input!.Version != text.Version)
        {
            return McqStore.Stale();
        }

        if (text.Content.Missing() is { } missing)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, missing);
        }

        var english = texts.SingleOrDefault(t => t.Language == McqLanguage.English);
        if (of.Id != McqLanguage.English)
        {
            var terms = await McqTerms.LoadAsync(tx, of, ct);
            if (McqCheck.Faults(english, text.Content, terms) is [var fault, ..])
            {
                return Problem.Detail(StatusCodes.Status422UnprocessableEntity, fault);
            }

            text = text with { Content = terms.Apply(text.Content, english?.Content) };
        }

        if (await OldGujaratiHasAsync(tx, text.Code, ct))
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "An older Gujarati MCQ has this code. It can be put in use when the older ones are archived.");
        }

        var at = clock.GetUtcNow();
        if (of.Id == McqLanguage.English)
        {
            await MarkTranslationsAsync(tx, set.Id, text, ct);
        }

        var token = rights!.Caller.Token;
        await PutInUseAsync(tx, set, of, text, token, at, ct);
        await tx.ExecuteAsync(
            $"update assessment.mcq_texts set state = {McqStore.InUse}, by_ai = false, topic = {text.Content.Topic}, subject = {text.Content.Subject}, approved_by = {token}, approved_at = {at} where set_id = {set.Id} and language = {of.Id}::citext",
            ct);
        await McqStore.HistoryAsync(tx, set.Id, of.Id, "approved", text, token, at, ct);
        await McqStore.AnnounceAsync(tx, of, set.Levels, clock, ct);

        await tx.CommitAsync(ct);
        return Results.Json(new Body(text.Version, McqStore.InUse), AssessmentJson.Answers.StandardMcqApproved);
    }

    // Other words than classes have now: the translations in use are to be looked at again, and stay in use meanwhile (MCQT-R13). Before the tables are written.
    private static async Task MarkTranslationsAsync(DbTx tx, int setId, McqStored english, CancellationToken ct)
    {
        var now = await McqStore.InUseAsync(tx, english.Code, McqLanguage.Of(McqLanguage.English)!, ct);
        if (now is not null && now.SameAs(english.Content))
        {
            return;
        }

        await tx.ExecuteAsync(
            $"update assessment.mcq_texts set state = {McqStore.LookAgain} where set_id = {setId} and language <> {McqLanguage.English}::citext and state = {McqStore.InUse}::citext", ct);
    }

    // The old Gujarati MCQs stay in use until they are archived; putting a text with the code of one in use would replace it.
    private static async Task<bool> OldGujaratiHasAsync(DbTx tx, string code, CancellationToken ct) =>
        (await tx.ListAsync(
            $"""select code::text as "Code" from assessment.mcq_archive where code = {code}::citext and archived_at is null""",
            row => row.Text("Code"),
            ct)).Count > 0;

    private static async Task PutInUseAsync(DbTx tx, McqSet set, McqLanguage language, McqStored text, int token, DateTimeOffset at, CancellationToken ct)
    {
        var words = text.Content;
        await tx.ExecuteAsync($"delete from assessment.standard_mcq_questions where mcq_code = {text.Code}::citext and deleted_at is null", ct);
        await tx.ExecuteAsync(
            $"delete from assessment.standard_mcqs where code = {text.Code}::citext and language_id = {language.LanguageId} and level_id <> all({set.Levels}) and deleted_at is null",
            ct);
        var kept = await tx.ListAsync(
            $"""
            update assessment.standard_mcqs
            set topic = {words.Topic}, subject = {words.Subject}, lesson = {words.Lesson}, name = {words.Name}, modified_at = {at}, modified_by = {token}
            where code = {text.Code}::citext and language_id = {language.LanguageId} and deleted_at is null
            returning level_id as "LevelId"
            """,
            row => row.Int("LevelId"),
            ct);
        foreach (var level in set.Levels.Except(kept))
        {
            await tx.ExecuteAsync(
                $"""
                insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order, created_at, created_by)
                values ({text.Code}::citext, {language.LanguageId}, {level}, {words.Topic}, {words.Subject}, {words.Lesson}, {words.Name}, {set.SortOrder}, {at}, {token})
                """,
                ct);
        }

        var position = 0;
        foreach (var q in words.Questions!)
        {
            position++;
            await tx.ExecuteAsync(
                $"""
                insert into assessment.standard_mcq_questions (mcq_code, question, answer, option1, option2, option3, reason_option1, reason_option2, reason_option3, sort_order, created_at, created_by)
                values ({text.Code}::citext, {q.Question}, {q.Answer}, {q.Option1 ?? string.Empty}, {q.Option2}, {q.Option3}, {q.Reason1}, {q.Reason2}, {q.Reason3}, {position}, {at}, {token})
                """,
                ct);
        }
    }
}
