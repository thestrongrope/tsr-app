using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A report by its key: a ready-made one of <see cref="ReportCatalog"/>, <c>made-{id}</c>, which someone made and this reader may open, or <c>asked-{id}</c>, a question this reader asked.</summary>
internal static class ReportFinder
{
    private const string Prefix = "made-";
    private const string AskedPrefix = "asked-";

    /// <summary>A report being made, which has no key of its own.</summary>
    public const string PreviewKey = "preview";

    public static string KeyOf(int id) => Prefix + id.ToString(CultureInfo.InvariantCulture);

    public static string AskedKeyOf(int id) => AskedPrefix + id.ToString(CultureInfo.InvariantCulture);

    public static bool IsAsked(string key) => IdOf(key, AskedPrefix) is not null;

    /// <summary>The reader's own question with this key; null for any other key.</summary>
    public static async Task<ReportQuestion?> QuestionAsync(NpgsqlDataSource db, Caller caller, string key, CancellationToken ct) =>
        IdOf(key, AskedPrefix) is { } id ? await MadeReports.FindQuestionAsync(db, id, caller.UserId, ct) : null;

    /// <summary>The made report with this key when it is the reader's own or shared; null for any other key.</summary>
    public static async Task<MadeReportSaved?> SavedAsync(NpgsqlDataSource db, Caller caller, string key, CancellationToken ct) =>
        IdOf(key, Prefix) is { } id ? await MadeReports.FindAsync(db, id, caller.UserId, ct) : null;

    /// <summary>The report to run: 404 for a key that is none, or is another's private report or question; 422, by name, when it uses a figure there no longer is.</summary>
    public static async Task<(ReportDefinition? Definition, MadeReportSaved? Saved, IResult? Refusal)> FindAsync(NpgsqlDataSource db, Caller caller, string key, CancellationToken ct)
    {
        if (ReportCatalog.Find(key) is { } ready)
        {
            return (ready, null, null);
        }

        if (await QuestionAsync(db, caller, key, ct) is { } question)
        {
            if (StudentQuestion.Parse(question.Definition) is not null)
            {
                return (null, null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, StudentQuestion.AskAgain));
            }

            var asked = Parse(question.Definition);
            return asked.IsSuccess
                ? (DefinitionOf(key, 1, SavedQuestions.TitleOf(asked.Value!), SavedQuestions.DescriptionOf(asked.Value!), asked.Value!), null, null)
                : (null, null, Gone(asked.Error!));
        }

        if (await SavedAsync(db, caller, key, ct) is not { } saved)
        {
            return (null, null, ReportOpening.UnknownReport());
        }

        var made = Parse(saved.Definition);
        return made.IsSuccess
            ? (DefinitionOf(key, saved.Version, saved.Title, MakerOf(saved, caller), made.Value!), saved, null)
            : (null, saved, Gone(made.Error!));
    }

    /// <summary>A definition as it was stored: it may name a figure there no longer is.</summary>
    public static Result<MadeReport> Parse(string definition) => MadeReport.Parse(JsonBody.Parse(Encoding.UTF8.GetBytes(definition)).Value!);

    private static IResult Gone(string why) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This report can no longer be prepared. " + why);

    private static int? IdOf(string key, string prefix) =>
        key.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && prefix + id.ToString(CultureInfo.InvariantCulture) == key
            ? id
            : null;

    public static ReportDefinition DefinitionOf(string key, int version, string title, string description, MadeReport made) =>
        new(key, version, title, description, ClassReportSource.Figures, PeriodKind.Last28Days, made.Columns, Order: null, Made: made);

    /// <summary>Who made it, in words.</summary>
    public static string MakerOf(MadeReportSaved saved, Caller reader)
    {
        if (saved.MakerId == reader.UserId)
        {
            return saved.Shared ? "Made by you, shared with staff" : "Made by you, only you see it";
        }

        return "Made by " + (saved.By ?? "a former member");
    }
}
