using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The payload of assessment.standard_mcqs_updated.</summary>
internal sealed record McqUpdated(int LanguageId, int LevelId, int Quizzes);

/// <summary>A lesson: its code without the language letters and the levels it is offered to.</summary>
internal sealed record McqSet(int Id, string Code, int[] Levels, int SortOrder);

/// <summary>A lesson's text in one language, as stored.</summary>
internal sealed record McqStored(string Language, string Code, McqContent Content, string State, int Version, bool ByAi);

/// <summary>What the history keeps: the text before a save or an approval.</summary>
internal sealed record McqBefore(string Topic, string Subject, string Lesson, string Name, IReadOnlyList<McqQuestion> Questions, string State, int Version);

/// <summary>The reads and writes of the MCQ page's own tables that its slices share. Nothing here touches the tables in use: only approving does.</summary>
internal static class McqStore
{
    public const string Draft = "draft";
    public const string InUse = "in_use";
    public const string LookAgain = "look_again";

    /// <summary>Tells lists and search that the standard MCQs of these levels in one language changed, one event for each level.</summary>
    public static async Task AnnounceAsync(DbTx tx, McqLanguage language, IEnumerable<int> levels, TimeProvider clock, CancellationToken ct)
    {
        foreach (var level in levels)
        {
            await Outbox.WriteAsync(tx, "assessment.standard_mcqs_updated", new McqUpdated(language.LanguageId, level, 1), AssessmentJson.Default.McqUpdated, clock, ct);
        }
    }

    /// <summary>
    /// Whether classes are offered the text of this code and language, in whatever wording: the tables in use hold it. An old Gujarati MCQ that is
    /// not archived is not the text of that code: it was never put in use from the page.
    /// </summary>
    public static async Task<bool> IsInUseAsync(DbTx tx, string code, McqLanguage language, CancellationToken ct) => (await tx.ListAsync(
        $"""
        select code::text as "Code" from assessment.standard_mcqs
        where code = {code}::citext and language_id = {language.LanguageId} and deleted_at is null
          and ({language.LanguageId} <> 3 or not exists (select 1 from assessment.mcq_archive a where a.code = {code}::citext and a.archived_at is null))
        limit 1
        """,
        row => row.Text("Code"),
        ct)).Count > 0;

    /// <summary>The words classes have for this code and language now; null when they have none. The headings are those of the lowest level.</summary>
    public static async Task<McqContent?> InUseAsync(DbTx tx, string code, McqLanguage language, CancellationToken ct)
    {
        var headings = await tx.ListAsync(
            $"""
            select topic::text as "Topic", subject::text as "Subject", lesson::text as "Lesson", name::text as "Name" from assessment.standard_mcqs
            where code = {code}::citext and language_id = {language.LanguageId} and deleted_at is null
            order by level_id, id limit 1
            """,
            row => new McqContent(row.TextOrNull("Topic"), row.TextOrNull("Subject"), row.TextOrNull("Lesson"), row.TextOrNull("Name"), []),
            ct);
        if (headings.Count == 0)
        {
            return null;
        }

        var questions = await tx.ListAsync(
            $"""
            select question::text as "Question", answer::text as "Answer", option1::text as "Option1", option2::text as "Option2", option3::text as "Option3",
                   reason_option1::text as "Reason1", reason_option2::text as "Reason2", reason_option3::text as "Reason3"
            from assessment.standard_mcq_questions where mcq_code = {code}::citext and deleted_at is null
            order by id
            """,
            row => new McqQuestion(
                row.TextOrNull("Question"), row.TextOrNull("Answer"), row.TextOrNull("Option1"), row.TextOrNull("Option2"), row.TextOrNull("Option3"),
                row.TextOrNull("Reason1"), row.TextOrNull("Reason2"), row.TextOrNull("Reason3")),
            ct);
        return (headings[0] with { Questions = questions }).Cleaned();
    }

    public static IResult NotFound() => Problem.Detail(StatusCodes.Status404NotFound, "Standard MCQ not found");

    public static IResult Stale() => Problem.Detail(StatusCodes.Status409Conflict, "Someone else saved this MCQ since you opened it. Open it again.");

    public static IResult Busy() => Problem.Detail(StatusCodes.Status409Conflict, "An update is already running. Try again in a minute.");

    /// <summary>The set, its row locked until the transaction ends, so two saves of one lesson follow each other.</summary>
    public static async Task<McqSet?> LockSetAsync(DbTx tx, int id, CancellationToken ct) => (await tx.ListAsync(
        $"""select id as "Id", code_tail::text as "Code", levels as "Levels", sort_order as "SortOrder" from assessment.mcq_sets where id = {id} for update""",
        ReadSet,
        ct)).SingleOrDefault();

    /// <summary>The set with this code, without a lock: for a reader.</summary>
    public static async Task<McqSet?> FindSetByCodeAsync(DbTx tx, string tail, CancellationToken ct) => (await tx.ListAsync(
        $"""select id as "Id", code_tail::text as "Code", levels as "Levels", sort_order as "SortOrder" from assessment.mcq_sets where code_tail = {tail}::citext""",
        ReadSet,
        ct)).SingleOrDefault();

    public static async Task<McqSet?> LockSetByCodeAsync(DbTx tx, string tail, CancellationToken ct) => (await tx.ListAsync(
        $"""select id as "Id", code_tail::text as "Code", levels as "Levels", sort_order as "SortOrder" from assessment.mcq_sets where code_tail = {tail}::citext for update""",
        ReadSet,
        ct)).SingleOrDefault();

    /// <summary>A new set, last in the order; null when the code is taken.</summary>
    public static async Task<McqSet?> InsertSetAsync(DbTx tx, string tail, int[] levels, CancellationToken ct) => (await tx.ListAsync(
        $"""
        insert into assessment.mcq_sets (code_tail, levels, sort_order)
        values ({tail}::citext, {levels}, (select coalesce(max(sort_order), 0) + 1 from assessment.mcq_sets))
        on conflict (code_tail) do nothing
        returning id as "Id", code_tail::text as "Code", levels as "Levels", sort_order as "SortOrder"
        """,
        ReadSet,
        ct)).SingleOrDefault();

    public static Task AddLevelAsync(DbTx tx, int setId, int level, CancellationToken ct) => tx.ExecuteAsync(
        $"update assessment.mcq_sets set levels = array(select distinct unnest(array_append(levels, {level})) order by 1) where id = {setId}",
        ct);

    /// <summary>The set's texts, English first, then Roman Urdu, then Gujarati.</summary>
    public static Task<List<McqStored>> TextsAsync(DbTx tx, int setId, CancellationToken ct) => tx.ListAsync(
        $"""
        select language::text as "Language", code::text as "Code", topic::text as "Topic", subject::text as "Subject", lesson::text as "Lesson", name::text as "Name",
               questions::text as "Questions", state::text as "State", version as "Version", by_ai as "ByAi"
        from assessment.mcq_texts where set_id = {setId}
        order by array_position(array['en', 'ur', 'gu'], language::text)
        """,
        row => new McqStored(
            row.Text("Language"),
            row.Text("Code"),
            new McqContent(
                row.Text("Topic"),
                row.Text("Subject"),
                row.Text("Lesson"),
                row.Text("Name"),
                JsonSerializer.Deserialize(row.Text("Questions"), AssessmentJson.Answers.IReadOnlyListMcqQuestion)).Cleaned(),
            row.Text("State"),
            row.Int("Version"),
            row.Bool("ByAi")),
        ct);

    /// <summary>
    /// Saves a draft of one language with the text before in the history, and returns its new version. The set's row is locked by the caller.
    /// <paramref name="app"/> is the AI app that drafted it, null for a person.
    /// </summary>
    public static async Task<int> SaveDraftAsync(
        DbTx tx, McqSet set, McqLanguage language, McqStored? before, McqContent text, int token, DateTimeOffset at, CancellationToken ct, string? app = null)
    {
        await HistoryAsync(tx, set.Id, language.Id, app is null ? "saved" : "drafted:" + app, before, token, at, ct);
        var code = before?.Code ?? language.CodeOf(set.Code);
        var version = (before?.Version ?? 0) + 1;
        var questions = JsonSerializer.Serialize(text.Questions!, AssessmentJson.Answers.IReadOnlyListMcqQuestion);
        var translation = language.Id != McqLanguage.English;
        await tx.ExecuteAsync(
            $"""
            insert into assessment.mcq_texts (set_id, language, code, topic, subject, lesson, name, questions, state, version, by_ai, english_version)
            values ({set.Id}, {language.Id}, {code}::citext, {text.Topic}, {text.Subject}, {text.Lesson}, {text.Name}, {questions}::jsonb, {Draft}, {version}, {app is not null},
                    (select version from assessment.mcq_texts where {translation} and set_id = {set.Id} and language = {McqLanguage.English}::citext))
            on conflict (set_id, language) do update set topic = excluded.topic, subject = excluded.subject, lesson = excluded.lesson, name = excluded.name,
                    questions = excluded.questions, state = excluded.state, version = excluded.version, by_ai = excluded.by_ai, english_version = excluded.english_version
            """,
            ct);
        return version;
    }

    public static async Task HistoryAsync(DbTx tx, int setId, string language, string action, McqStored? before, int token, DateTimeOffset at, CancellationToken ct)
    {
        var text = before is null
            ? null
            : JsonSerializer.Serialize(
                new McqBefore(
                    before.Content.Topic!, before.Content.Subject!, before.Content.Lesson!, before.Content.Name!, before.Content.Questions!, before.State, before.Version),
                AssessmentJson.Answers.McqBefore);
        await tx.ExecuteAsync(
            $"insert into assessment.mcq_text_history (set_id, language, action, by_token, at, before) values ({setId}, {language}, {action}, {token}, {at}, {text}::jsonb)",
            ct);
    }

    private static McqSet ReadSet(DbRow row) => new(row.Int("Id"), row.Text("Code"), row.IntArray("Levels"), row.Int("SortOrder"));
}
