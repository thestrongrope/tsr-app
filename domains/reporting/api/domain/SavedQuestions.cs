using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A latest question as it is listed. <paramref name="Question"/> is its number, for the connector's tools only; a route names it by <paramref name="Key"/>.</summary>
internal sealed record AskedQuestion(
    string Key, string Title, string Description, string? App, string AskedAt, int Times, string? Search, string? From, string? To, bool CanSave, bool NeedsDays,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] int? Question = null);

internal sealed record QuestionsAnswer(IReadOnlyList<AskedQuestion> Questions);

/// <summary>Keeping a question under a title and a short name, and the words of the latest ones: what the routes and the connector's tools share.</summary>
internal static class SavedQuestions
{
    public const int LatestShown = 20;
    public const int MostShown = 200;
    public const string BadCount = "Count must be a number from 1 to 200";
    public const string BadShortName = "The short name needs 2 to 40 letters, digits or dashes";
    public const string BadDays = "Days must be 7, 28, 90 or 365";
    public const string NoSearch = "A search is not saved with a report";
    public const string Unknown = "Question not found";

    private const int MostReports = 100;
    private const int ShortestTitle = 3;
    private const int LongestTitle = 80;
    private const int ShortestName = 2;
    private const int LongestName = 40;

    public static string? TitleRefusal(string title) =>
        title.Length is < ShortestTitle or > LongestTitle || title.Any(char.IsControl) ? "The title needs 3 to 80 characters" : null;

    /// <summary>A short name as sent: a text, or null for none.</summary>
    public static (string? Name, string? Refusal) ShortNameOf(JsonElement asked) => asked.ValueKind switch
    {
        JsonValueKind.Null => (null, null),
        JsonValueKind.String => ShortNameOf(asked.GetString()!),
        _ => (null, BadShortName),
    };

    /// <summary>Not all digits, so that it is never taken for a question's number.</summary>
    public static (string? Name, string? Refusal) ShortNameOf(string sent)
    {
        var name = sent.Trim();
        var fits = name.Length is >= ShortestName and <= LongestName && char.IsAsciiLetterOrDigit(name[0])
            && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') && !name.All(char.IsAsciiDigit);
        return fits ? (name, null) : (null, BadShortName);
    }

    /// <summary>Saves a private report of the member; <paramref name="app"/> is the connected AI app it is saved through. The key, else why not.</summary>
    public static async Task<(string? Key, string? Refusal)> SaveAsync(
        NpgsqlDataSource db, int userId, string title, MadeReport made, string? shortName, string? app, CancellationToken ct)
    {
        var (result, id) = await MadeReports.CreateAsync(db, userId, title, made.ToJson(), MostReports, ct, shortName, app);
        return result == MadeReportSaving.Saved ? (ReportFinder.KeyOf(id), null) : (null, WhyNot(result, shortName));
    }

    public static string WhyNot(MadeReportSaving result, string? shortName) => result switch
    {
        MadeReportSaving.TooMany => "You have 100 reports already. Delete one first.",
        MadeReportSaving.NameTaken => "You already use the short name " + shortName,
        MadeReportSaving.SharedNameTaken => "A shared report already uses the short name " + shortName,
        // A deleted account saves nothing.
        _ => "You do not have permission to do that",
    };

    /// <summary>The route's refusal of <see cref="WhyNot"/>.</summary>
    public static IResult Refusal(string why) =>
        why == WhyNot(MadeReportSaving.NotSaved, null) ? ReportOpening.Refused(noAccess: true, invalid: null) : Problem.Detail(StatusCodes.Status422UnprocessableEntity, why);

    /// <summary>What a latest question is saved as, with <paramref name="days"/> in place of its period when given; a search, and fixed dates without days, are refused.</summary>
    public static (MadeReport? Made, string? Refusal) ToSave(ReportQuestion question, int? days)
    {
        if (question.Search is not null)
        {
            return (null, NoSearch);
        }

        if (question.From is not null && days is null)
        {
            return (null, "This question has fixed dates: give days (7, 28, 90 or 365)");
        }

        var made = ReportFinder.Parse(question.Definition);
        return made.IsSuccess ? (made.Value! with { Days = days ?? made.Value!.Days }, null) : (null, made.Error);
    }

    /// <summary>The columns chosen, and the grouping: what a question is called until it is given a title.</summary>
    public static string TitleOf(MadeReport made)
    {
        var chosen = string.Join(", ", made.Columns.Skip(made.GroupBy is null ? 0 : 2).Select(c => c.Label));
        var title = chosen.Length == 0 ? "Classes" : chosen;
        if (made.GroupBy is { } group)
        {
            title += " by " + group.Label.ToLowerInvariant();
        }

        return title.Length <= LongestTitle ? title : title[..LongestTitle].TrimEnd();
    }

    /// <summary>The conditions, grouping, order, period and gender in words, so that two questions with the same columns can be told apart.</summary>
    public static string DescriptionOf(MadeReport made)
    {
        string?[] words =
        [
            made.InWords(),
            made.Days is { } days ? $"Last {days} days" : null,
            made.Gender switch { 1 => "Gents", 2 => "Ladies", _ => null },
        ];
        return string.Join(". ", words.Where(w => !string.IsNullOrEmpty(w)));
    }

    /// <summary>A count as a query sends it: 20 when not given, null when it is none from 1 to 200.</summary>
    public static int? CountOf(string? asked) =>
        asked is null ? LatestShown : int.TryParse(asked, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is >= 1 and <= MostShown ? count : null;

    public static async Task<IReadOnlyList<AskedQuestion>> LatestAsync(NpgsqlDataSource db, ClassReports reports, Caller caller, int count, CancellationToken ct) =>
        await ListedAsync(reports, caller, await MadeReports.ListQuestionsAsync(db, caller.UserId, count, ct), numbered: false, ct);

    /// <summary>The reader's questions in words, in the order given. <paramref name="numbered"/>: for the connector's tools, with their numbers.</summary>
    public static async Task<IReadOnlyList<AskedQuestion>> ListedAsync(ClassReports reports, Caller caller, IReadOnlyList<ReportQuestion> questions, bool numbered, CancellationToken ct)
    {
        var students = questions.Select(q => (q.Id, Asked: StudentQuestion.Parse(q.Definition))).Where(q => q.Asked is not null).ToDictionary(q => q.Id, q => q.Asked!);
        // A class is named only while it is in the reader's reach.
        var codes = students.Count == 0 ? null : await reports.ClassCodesAsync(caller, [.. students.Values.Select(s => s.ClassId)], ct);
        return [.. questions.Select(q => students.TryGetValue(q.Id, out var student) ? StudentOf(q, student, codes!.GetValueOrDefault(student.ClassId), numbered) : ListedOf(q, numbered))];
    }

    public static string StudentTitle(int student, string? code) =>
        string.Create(CultureInfo.InvariantCulture, $"Student {student}") + (code is null ? string.Empty : ", " + code);

    // TSR's screens do not run one, so only the AI app is offered to save it.
    private static AskedQuestion StudentOf(ReportQuestion question, StudentQuestion student, string? code, bool numbered) => new(
        ReportFinder.AskedKeyOf(question.Id), StudentTitle(student.Student, code), student.InWords(question.Days, question.From, question.To), AppOf(question),
        ReportRunning.Stamp(question.LastAskedAt), question.Times, null, question.From, question.To, CanSave: numbered, NeedsDays: false, numbered ? question.Id : null);

    private static string? AppOf(ReportQuestion question) => question.App is { } app ? ConnectedAppTitles.Of(app) : null;

    // A question that names a figure there no longer is stays listed, to be seen and removed.
    private static AskedQuestion ListedOf(ReportQuestion question, bool numbered)
    {
        var made = ReportFinder.Parse(question.Definition);
        return new AskedQuestion(
            ReportFinder.AskedKeyOf(question.Id), made.IsSuccess ? TitleOf(made.Value!) : "A question that can no longer be prepared",
            made.IsSuccess ? DescriptionOf(made.Value!) : made.Error!, AppOf(question), ReportRunning.Stamp(question.LastAskedAt),
            question.Times, question.Search, question.From, question.To, CanSave: made.IsSuccess && question.Search is null, NeedsDays: question.From is not null,
            numbered ? question.Id : null);
    }
}
