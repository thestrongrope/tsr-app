using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A run as it is read. <paramref name="Id"/> and <paramref name="Rows"/> are null for what a question kept without a run holds; its gender is the question's own, if it has one.</summary>
internal sealed record HistoryRun(
    long? Id, string RanAt, string? App, int? Gender, string? Level, string? Country, string? City, string? Search, string? From, string? To, bool DatesChosen, int? Rows);

/// <summary>One report of the reader's history.</summary>
internal sealed record HistoryEntry(string Key, string Title, string Description, string? App, string LastRunAt, int Times, bool CanOpen, bool CanSave, bool NeedsDays, HistoryRun? Last);

internal sealed record HistoryAnswer(IReadOnlyList<HistoryEntry> Entries);

internal sealed record RunsAnswer(string Key, string Title, bool CanOpen, IReadOnlyList<HistoryRun> Runs);

/// <summary>An entry as latest_questions lists it: the fields of a latest question, and the last run.</summary>
internal sealed record LatestQuestion(
    string Key, string Title, string Description, string? App, string AskedAt, int Times, string? Search, string? From, string? To, bool CanSave, bool NeedsDays,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Question,
    bool CanOpen, HistoryRun? Last);

internal sealed record LatestAnswer(IReadOnlyList<LatestQuestion> Questions);

/// <summary>The reader's history in words: what the routes and latest_questions share. Titles and access are those of today.</summary>
internal static class ReportRuns
{
    public const string NoLongerThere = "A report that is no longer there";

    /// <summary>The entries, the latest first; with <paramref name="key"/> only that one. <paramref name="forTool"/>: an AI app is not told who made another's report.</summary>
    public static async Task<IReadOnlyList<HistoryEntry>> EntriesAsync(
        NpgsqlDataSource db, ClassReports reports, Caller caller, int count, bool forTool, CancellationToken ct, string? key = null)
    {
        var kept = await ReportHistory.EntriesAsync(db, caller.UserId, count, ct, key);
        return await InWordsAsync(db, reports, caller, kept, forTool, ct);
    }

    /// <summary>The runs of one entry; null when the reader has none of that key.</summary>
    public static async Task<RunsAnswer?> OfAsync(NpgsqlDataSource db, ClassReports reports, Caller caller, string key, int count, bool forTool, CancellationToken ct)
    {
        if ((await EntriesAsync(db, reports, caller, 1, forTool, ct, key)) is not [var entry])
        {
            return null;
        }

        var runs = await ReportHistory.RunsAsync(db, caller.UserId, key, count, ct);
        return new RunsAnswer(entry.Key, entry.Title, entry.CanOpen, [.. runs.Select(RunOf)]);
    }

    public static async Task<IReadOnlyList<LatestQuestion>> LatestAsync(NpgsqlDataSource db, ClassReports reports, Caller caller, int count, CancellationToken ct)
    {
        var kept = await ReportHistory.EntriesAsync(db, caller.UserId, count, ct);
        var entries = await InWordsAsync(db, reports, caller, kept, forTool: true, ct);
        return [.. entries.Zip(kept, (entry, was) => LatestOf(entry, was.Question))];
    }

    private static async Task<IReadOnlyList<HistoryEntry>> InWordsAsync(
        NpgsqlDataSource db, ClassReports reports, Caller caller, IReadOnlyList<ReportHistoryItem> kept, bool forTool, CancellationToken ct)
    {
        var questions = await SavedQuestions.ListedAsync(reports, caller, [.. kept.Select(e => e.Question).OfType<ReportQuestion>()], numbered: forTool, ct);
        var asked = questions.ToDictionary(q => q.Key);
        var made = (await MadeReports.ListAsync(db, caller.UserId, ct)).ToDictionary(r => ReportFinder.KeyOf(r.Id));
        return [.. kept.Select(e => e.Question is { } question ? AskedOf(e, question, asked[e.Key]) : RunOf(e, made.GetValueOrDefault(e.Key), caller, forTool))];
    }

    private static HistoryEntry AskedOf(ReportHistoryItem kept, ReportQuestion question, AskedQuestion words)
    {
        // A question about a student has no page, so it neither opens nor has filters of its own.
        var student = StudentQuestion.Parse(question.Definition) is not null;
        var parsed = student ? default : ReportFinder.Parse(question.Definition);
        var (opens, gender) = !student && parsed.IsSuccess ? (true, parsed.Value!.Gender) : (false, null);
        var last = kept.Last is { } run ? RunOf(run) : student ? null : NotRunOf(question, gender);
        return new HistoryEntry(
            kept.Key, words.Title, words.Description, kept.Last is null ? words.App : last!.App, words.AskedAt, words.Times, opens, words.CanSave, words.NeedsDays, last);
    }

    // A ready-made or made report. One that is gone, or no longer the reader's to open, never shows its old title.
    private static HistoryEntry RunOf(ReportHistoryItem kept, MadeReportSaved? saved, Caller caller, bool forTool)
    {
        var (title, description, opens) = (NoLongerThere, string.Empty, false);
        if (ReportCatalog.Find(kept.Key) is { } ready)
        {
            (title, description, opens) = (ready.Title, ready.Description, true);
        }
        else if (saved is not null)
        {
            var maker = forTool && saved.MakerId != caller.UserId ? ReportShelves.SharedByStaff : ReportFinder.MakerOf(saved, caller);
            (title, description, opens) = (saved.Title, maker, ReportFinder.Parse(saved.Definition).IsSuccess);
        }

        var last = kept.Last is { } run ? RunOf(run) : null;
        return new HistoryEntry(kept.Key, title, description, last?.App, ReportRunning.Stamp(kept.LastRunAt), kept.Times, opens, CanSave: false, NeedsDays: false, last);
    }

    private static HistoryRun RunOf(ReportHistoryRow run) => new(
        run.Id, ReportRunning.Stamp(run.RanAt), TitleOfApp(run.App), run.Gender, run.Level, run.Country, run.City, run.Search, run.From, run.To, run.DatesChosen, run.Rows);

    // A question kept before there was a history: it still asks the same thing.
    private static HistoryRun NotRunOf(ReportQuestion question, int? gender) => new(
        null, ReportRunning.Stamp(question.LastAskedAt), TitleOfApp(question.App), gender, null, null, null, question.Search, question.From, question.To,
        (question.From ?? question.To) is not null, null);

    private static string? TitleOfApp(string? app) => app is null ? null : ConnectedAppTitles.Of(app);

    // A question's own search, dates and app, as before; another entry's are its last run's, the dates only when they were chosen.
    private static LatestQuestion LatestOf(HistoryEntry entry, ReportQuestion? question)
    {
        var chosen = entry.Last is { DatesChosen: true } ? entry.Last : null;
        return new LatestQuestion(
            entry.Key, entry.Title, entry.Description, question is null ? entry.App : TitleOfApp(question.App), entry.LastRunAt, entry.Times,
            question is null ? entry.Last?.Search : question.Search, question is null ? chosen?.From : question.From, question is null ? chosen?.To : question.To,
            entry.CanSave, entry.NeedsDays, question?.Id, entry.CanOpen, entry.Last);
    }
}
