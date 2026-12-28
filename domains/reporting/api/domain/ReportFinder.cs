using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A report by its key: a ready-made one of <see cref="ReportCatalog"/>, or <c>made-{id}</c>, which someone made and this reader may open.</summary>
internal static class ReportFinder
{
    private const string Prefix = "made-";

    public static string KeyOf(int id) => Prefix + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>The made report with this key when it is the reader's own or shared; null for any other key.</summary>
    public static async Task<MadeReportSaved?> SavedAsync(NpgsqlDataSource db, Caller caller, string key, CancellationToken ct) =>
        key.StartsWith(Prefix, StringComparison.Ordinal) && int.TryParse(key.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && KeyOf(id) == key
            ? await MadeReports.FindAsync(db, id, caller.UserId, ct)
            : null;

    /// <summary>The report to run: 404 for a key that is none, or is another's private report; 422, by name, when it uses a figure there no longer is.</summary>
    public static async Task<(ReportDefinition? Definition, MadeReportSaved? Saved, IResult? Refusal)> FindAsync(NpgsqlDataSource db, Caller caller, string key, CancellationToken ct)
    {
        if (ReportCatalog.Find(key) is { } ready)
        {
            return (ready, null, null);
        }

        if (await SavedAsync(db, caller, key, ct) is not { } saved)
        {
            return (null, null, ReportOpening.UnknownReport());
        }

        var made = MadeReport.Parse(JsonBody.Parse(Encoding.UTF8.GetBytes(saved.Definition)).Value!);
        return made.IsSuccess
            ? (DefinitionOf(key, saved.Version, saved.Title, MakerOf(saved, caller), made.Value!), saved, null)
            : (null, saved, Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This report can no longer be prepared. " + made.Error));
    }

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
