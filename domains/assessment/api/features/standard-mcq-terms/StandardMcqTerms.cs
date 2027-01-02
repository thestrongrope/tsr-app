using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqTerms;

// Slice: GET /standard-mcqs/terms?language= -> {terms: [{kind, english, text}]}; PUT /standard-mcqs/terms {language, kind, english, text} -> {}: one agreed name; an empty text removes a word (MCQT-R2, R8). Contract: spec/api.yaml.
// Order of a read: standard-mcqs:update or standard-mcqs:review (401, 403), a language other than English (422). Of a write: standard-mcqs:update (401; 403, or 404 for a reviewer), body (413, 422), the term (422), the lock 5001 (409).
// A changed topic or subject name is written at once to the translations of that language whose English is in use under it, in the page's tables and in use, so one book never stands under two names:
// history "renamed", the update events, no new version. Class copies are not touched. One transaction.

internal static class StandardMcqTermsSlice
{
    private const string ChooseLanguage = "Choose a language to be reviewed";
    private const string Renamed = "renamed";
    private const int MaxTexts = 5000;

    internal sealed record Input(string? Language, string? Kind, string? English, string? Text);

    internal sealed record Body(IReadOnlyList<McqTerm> Terms);

    internal sealed record Saved();

    public static IEndpointRouteBuilder MapStandardMcqTerms(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/standard-mcqs/terms", ReadAsync).RequireMember(createsMember: true);
        routes.MapPut("/standard-mcqs/terms", WriteAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ReadAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await McqAccess.ReviewGuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (TranslationOf(context.Request.Query["language"].ToString()) is not { } language)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, ChooseLanguage);
        }

        await using var tx = await source.BeginAsync(ct);
        var terms = await McqTerms.LoadAsync(tx, language, ct);
        return Results.Json(new Body(terms.All), AssessmentJson.Answers.StandardMcqTerms);
    }

    private static async Task<IResult> WriteAsync(
        HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqTermInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var language = TranslationOf(input!.Language);
        var term = new McqTerm(input.Kind ?? string.Empty, (input.English ?? string.Empty).Trim(), (input.Text ?? string.Empty).Trim());
        if (Fault(language, term) is { } fault)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, fault);
        }

        await using var tx = await source.BeginAsync(ct);
        if (!await AssessmentLocks.TryTakeAsync(tx, AssessmentLocks.StandardMcqUpdate, ct))
        {
            return McqStore.Busy();
        }

        await SaveAsync(tx, language!, term, caller!.Token, clock.GetUtcNow(), ct);
        if (term.Kind != McqTerms.Word)
        {
            await RenameAsync(tx, language!, term, caller.Token, clock, ct);
        }

        await tx.CommitAsync(ct);
        return Results.Json(new Saved(), AssessmentJson.Answers.StandardMcqTermSaved);
    }

    private static McqLanguage? TranslationOf(string? id) => McqLanguage.Of(id) is { } language && language.Id != McqLanguage.English ? language : null;

    private static string? Fault(McqLanguage? language, McqTerm term)
    {
        if (language is null)
        {
            return ChooseLanguage;
        }

        if (term.Kind is not (McqTerms.Topic or McqTerms.Subject or McqTerms.Word))
        {
            return "Choose topic, subject or word";
        }

        var name = term.Kind == McqTerms.Word ? McqField.Optional("name", term.Text, McqField.Long) : McqField.Required("name", term.Text, McqField.Long);
        return McqField.Required("English", term.English, McqField.Long) ?? name;
    }

    // An empty text is only a word's: it removes it.
    private static Task<int> SaveAsync(DbTx tx, McqLanguage language, McqTerm term, int token, DateTimeOffset at, CancellationToken ct)
    {
        if (term.Text.Length == 0)
        {
            return tx.ExecuteAsync(
                $"delete from assessment.mcq_terms where language = {language.Id}::citext and kind = {term.Kind}::citext and english = {term.English}::citext", ct);
        }

        return tx.ExecuteAsync(
            $"""
            insert into assessment.mcq_terms (language, kind, english, text, changed_by, changed_at)
            values ({language.Id}, {term.Kind}, {term.English}, {term.Text}, {token}, {at})
            on conflict (language, kind, english) do update set text = excluded.text, changed_by = excluded.changed_by, changed_at = excluded.changed_at
            """,
            ct);
    }

    // The translations of the lessons whose English is in use under this topic or subject, and that have another name for it. A heading that is only a draft renames
    // nothing: its translations take the name when they are next put in use.
    private static async Task RenameAsync(DbTx tx, McqLanguage language, McqTerm term, int token, TimeProvider clock, CancellationToken ct)
    {
        var topic = term.Kind == McqTerms.Topic;
        var sets = await tx.ListAsync(
            $"""
            select t.set_id as "SetId" from assessment.mcq_texts t
            join assessment.mcq_texts en on en.set_id = t.set_id and en.language = 'en'
            where t.language = {language.Id}::citext
              and exists (
                    select 1 from assessment.standard_mcqs u
                    where u.code = en.code and u.language_id = {McqLanguage.Of(McqLanguage.English)!.LanguageId} and u.deleted_at is null
                      and btrim((case when {topic} then u.topic else u.subject end)::text)::citext = {term.English}::citext)
              and (case when {topic} then t.topic else t.subject end)::text <> {term.Text}
            order by t.set_id limit {MaxTexts}
            """,
            row => row.Int("SetId"),
            ct);
        foreach (var setId in sets)
        {
            await RenameOneAsync(tx, setId, language, term, token, clock, ct);
        }
    }

    private static async Task RenameOneAsync(DbTx tx, int setId, McqLanguage language, McqTerm term, int token, TimeProvider clock, CancellationToken ct)
    {
        _ = await McqStore.LockSetAsync(tx, setId, ct);
        var text = (await McqStore.TextsAsync(tx, setId, ct)).Single(t => t.Language == language.Id);
        var topic = term.Kind == McqTerms.Topic ? term.Text : text.Content.Topic!;
        var subject = term.Kind == McqTerms.Subject ? term.Text : text.Content.Subject!;
        await McqStore.HistoryAsync(tx, setId, language.Id, Renamed, text, token, clock.GetUtcNow(), ct);
        await tx.ExecuteAsync($"update assessment.mcq_texts set topic = {topic}, subject = {subject} where set_id = {setId} and language = {language.Id}::citext", ct);

        // Only rows of the text itself: a code an old Gujarati MCQ still has is not this text's.
        if (!await McqStore.IsInUseAsync(tx, text.Code, language, ct))
        {
            return;
        }

        var levels = await tx.ListAsync(
            $"""
            update assessment.standard_mcqs set topic = {topic}, subject = {subject}, modified_at = {clock.GetUtcNow()}, modified_by = {token}
            where code = {text.Code}::citext and language_id = {language.LanguageId} and deleted_at is null
            returning level_id as "LevelId"
            """,
            row => row.Int("LevelId"),
            ct);
        await McqStore.AnnounceAsync(tx, language, levels.Distinct(), clock, ct);
    }
}
