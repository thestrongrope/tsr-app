using System.Text.Json;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>One draft translation as an AI app sends it.</summary>
internal sealed record McqDraft(int? Id, int? Version, int? EnglishVersion, string? Lesson, string? Name, IReadOnlyList<McqQuestion>? Questions);

/// <summary>An MCQ to translate: its English text, the version of the draft there is (0 for none) and translations of its subject in use, for the wording.</summary>
internal sealed record McqToTranslate(int Id, string Code, McqContent English, int EnglishVersion, int Version, IReadOnlyList<McqContent> Examples);

internal sealed record McqToTranslateAnswer(IReadOnlyList<McqToTranslate> Mcqs, IReadOnlyList<McqTerm> Terms, int Total, int? NextOffset);

internal sealed record McqDraftResult(int Id, bool Saved, string? Fault);

internal sealed record McqDraftsAnswer(int Saved, IReadOnlyList<McqDraftResult> Results);

/// <summary>
/// Drafting translations through a member's AI app (MCQT-R11): what is offered and what is saved. An app can only save drafts, and only over no text or a draft of
/// its own that nobody has touched. An editor may draft any MCQ, those assigned to them first; a reviewer only those assigned to them.
/// </summary>
internal static class McqDrafts
{
    private const int MostAtOnce = 5;
    private const int MostExamples = 2;
    private const string Changed = "The text has changed since it was read. Find it again.";
    private const string Shape = "Each draft needs id, version, englishVersion, lesson, name and questions";

    private sealed record Found(int SetId, int Total);

    public static async Task<(string Answer, int Count)> FindAsync(
        NpgsqlDataSource source, Permissions permissions, Caller caller, string language, string? subject, int offset, CancellationToken ct)
    {
        var of = McqLanguage.Of(language)!;
        var rights = await McqAccess.RightsAsync(permissions, caller, ct) ?? throw new InvalidOperationException("The caller may not translate MCQs.");
        await using var tx = await source.BeginAsync(ct);
        var found = await OfferedAsync(tx, rights, of, (subject ?? string.Empty).Trim().Replace("\0", string.Empty, StringComparison.Ordinal), offset, ct);
        var mcqs = new List<McqToTranslate>();
        foreach (var (setId, _) in found)
        {
            var texts = await McqStore.TextsAsync(tx, setId, ct);
            var english = texts.Single(t => t.Language == McqLanguage.English);
            var draft = texts.SingleOrDefault(t => t.Language == of.Id);
            var examples = await ExamplesAsync(tx, of, english.Content.Subject!, ct);
            mcqs.Add(new McqToTranslate(
                setId, draft?.Code ?? of.CodeOf(McqLanguage.TailOf(english.Code)), english.Content, english.Version, draft?.Version ?? 0, examples));
        }

        var terms = await McqTerms.LoadAsync(tx, of, ct);
        var total = found.Count == 0 ? 0 : found[0].Total;
        var next = offset + mcqs.Count < total ? offset + mcqs.Count : (int?)null;
        return (JsonSerializer.Serialize(new McqToTranslateAnswer(mcqs, terms.All, total, next), AssessmentJson.Answers.McqToTranslateAnswer), mcqs.Count);
    }

    public static async Task<(string? Refusal, string Answer, int Count)> SaveAsync(
        NpgsqlDataSource source, Permissions permissions, Caller caller, McqLanguage language, JsonElement drafts, string app, TimeProvider clock, CancellationToken ct)
    {
        var (read, refusal) = Read(drafts);
        if (refusal is not null)
        {
            return (refusal, string.Empty, 0);
        }

        var rights = await McqAccess.RightsAsync(permissions, caller, ct) ?? throw new InvalidOperationException("The caller may not translate MCQs.");
        var results = new List<McqDraftResult>();
        foreach (var draft in read!)
        {
            var fault = await SaveOneAsync(source, rights, language, draft, app, clock, ct);
            results.Add(new McqDraftResult(draft.Id!.Value, fault is null, fault));
        }

        var saved = results.Count(r => r.Saved);
        return (null, JsonSerializer.Serialize(new McqDraftsAnswer(saved, results), AssessmentJson.Answers.McqDraftsAnswer), saved);
    }

    private static (IReadOnlyList<McqDraft>? Drafts, string? Refusal) Read(JsonElement sent)
    {
        if (sent.ValueKind != JsonValueKind.Array || sent.GetArrayLength() is < 1 or > MostAtOnce)
        {
            return (null, $"Give 1 to {MostAtOnce} drafts");
        }

        try
        {
            var drafts = sent.Deserialize(AssessmentJson.Answers.McqDraftList)!;
            return drafts.Any(d => d?.Id is null || d.Version is null || d.EnglishVersion is null) ? (null, Shape) : (drafts, null);
        }
        catch (JsonException)
        {
            return (null, Shape);
        }
    }

    // Null when it was saved. One transaction for each draft, so that one refused draft takes no other with it.
    private static async Task<string?> SaveOneAsync(
        NpgsqlDataSource source, McqRights rights, McqLanguage language, McqDraft draft, string app, TimeProvider clock, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var set = await McqStore.LockSetAsync(tx, draft.Id!.Value, ct);
        if (set is null || !await McqAccess.MayAsync(tx, rights, set.Id, language.Id, ct))
        {
            return "Standard MCQ not found";
        }

        var texts = await McqStore.TextsAsync(tx, set.Id, ct);
        var english = texts.SingleOrDefault(t => t.Language == McqLanguage.English);
        var before = texts.SingleOrDefault(t => t.Language == language.Id);
        if (english is null)
        {
            return "This MCQ has no English text.";
        }

        if (english.Content.Questions!.Count == 0)
        {
            return "The English has no question.";
        }

        if (before is not null && await NotTheAppsAsync(tx, before, language, ct) is { } theirs)
        {
            return theirs;
        }

        if (draft.Version != (before?.Version ?? 0) || draft.EnglishVersion != english.Version)
        {
            return Changed;
        }

        var terms = await McqTerms.LoadAsync(tx, language, ct);
        var content = terms.Apply(new McqContent(null, null, draft.Lesson, draft.Name, draft.Questions).Cleaned(), english.Content);
        var fault = content.Fault() ?? (McqCheck.Faults(english, content, terms) is [var first, ..] ? first : null);
        if (fault is not null)
        {
            return fault;
        }

        await McqStore.SaveDraftAsync(tx, set, language, before, content, rights.Caller.Token, clock.GetUtcNow(), ct, app);
        await tx.CommitAsync(ct);
        return null;
    }

    // Why a text that is there is not for an app to write over.
    private static async Task<string?> NotTheAppsAsync(DbTx tx, McqStored before, McqLanguage language, CancellationToken ct)
    {
        if (before.State == McqStore.LookAgain)
        {
            return "This MCQ is to be looked at again.";
        }

        if (await McqStore.IsInUseAsync(tx, before.Code, language, ct))
        {
            return "This MCQ is in use.";
        }

        return before.ByAi ? null : "A person has edited this draft.";
    }

    // Lessons whose English is in use and whose translation is missing or an app's own draft. Those with no text yet come before the drafts, so that the next call after a save
    // brings new ones.
    private static Task<List<Found>> OfferedAsync(DbTx tx, McqRights rights, McqLanguage language, string subject, int offset, CancellationToken ct) => tx.ListAsync(
        $"""
        select s.id as "SetId", count(*) over ()::int as "Total"
        from assessment.mcq_sets s
        join assessment.mcq_texts en on en.set_id = s.id and en.language = 'en' and en.state = {McqStore.InUse}::citext
        left join assessment.mcq_texts t on t.set_id = s.id and t.language = {language.Id}::citext
        left join assessment.mcq_assignments a on a.set_id = s.id and a.language = {language.Id}::citext and a.token = {rights.Caller.Token}
        where (t.set_id is null or (t.by_ai and t.state = {McqStore.Draft}::citext))
          and jsonb_array_length(en.questions) > 0
          and ({rights.Editor} or a.token is not null)
          and ({subject} = '' or strpos(lower(en.subject::text), lower({subject})) > 0)
        order by (a.token is null), (t.set_id is not null), rtrim(s.code_tail::text) collate "geo_ci_ai", s.sort_order
        limit {MostAtOnce} offset {offset}
        """,
        row => new Found(row.Int("SetId"), row.Int("Total")),
        ct);

    private static Task<List<McqContent>> ExamplesAsync(DbTx tx, McqLanguage language, string subject, CancellationToken ct) => tx.ListAsync(
        $"""
        select t.topic::text as "Topic", t.subject::text as "Subject", t.lesson::text as "Lesson", t.name::text as "Name", t.questions::text as "Questions"
        from assessment.mcq_texts t
        join assessment.mcq_texts en on en.set_id = t.set_id and en.language = 'en'
        where t.language = {language.Id}::citext and t.state in ({McqStore.InUse}::citext, {McqStore.LookAgain}::citext) and en.subject = {subject}::citext
        order by t.set_id
        limit {MostExamples}
        """,
        row => new McqContent(
            row.Text("Topic"), row.Text("Subject"), row.Text("Lesson"), row.Text("Name"),
            JsonSerializer.Deserialize(row.Text("Questions"), AssessmentJson.Answers.IReadOnlyListMcqQuestion)).Cleaned(),
        ct);
}
