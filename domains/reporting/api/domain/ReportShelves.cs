using System.Text.Json.Serialization;
using Npgsql;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>The reports a reader has, by group and in order: their own, those shared by others, then the ready-made ones. The app's list and the connector's.</summary>
internal static class ReportShelves
{
    public const string SharedByStaff = "Shared by staff";

    // A tool's answer has no layout. Only a made report has a short name and Mine; MadeWith, the AI app it was saved through, is for its maker.
    internal sealed record Entry(
        string Key, string Title, string Description,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Layout,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ShortName = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MadeWith = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Mine = null)
    {
        /// <summary>The entry with what a tool gives: no layout, and not the name of who made another's report.</summary>
        public static Entry ForTool(Entry entry, bool anothers) =>
            entry with { Layout = null, MadeWith = null, Mine = null, Description = anothers ? SharedByStaff : entry.Description };
    }

    internal sealed record Group(string Title, IReadOnlyList<Entry> Reports);

    private static readonly IReadOnlyList<Group> Ready =
        [.. ReportCatalog.Shelves.Select(s => new Group(s.Title, [.. s.Reports.Select(r => new Entry(r.Definition.Key, r.Name, r.Line, LayoutName(r.Definition.Layout)))]))];

    /// <summary><paramref name="shown"/> gets each entry and whether another member made it.</summary>
    public static async Task<IReadOnlyList<Group>> ListAsync(NpgsqlDataSource db, Caller caller, Func<Entry, bool, Entry> shown, CancellationToken ct)
    {
        var saved = (await MadeReports.ListAsync(db, caller.UserId, ct)).ToLookup(r => r.MakerId == caller.UserId);
        List<Group> made = [Made("My reports", saved[true], caller), Made(SharedByStaff, saved[false], caller)];
        return
        [
            .. made.Where(g => g.Reports.Count > 0).Select(g => g with { Reports = [.. g.Reports.Select(r => shown(r, g.Title == SharedByStaff))] }),
            .. Ready.Select(g => g with { Reports = [.. g.Reports.Select(r => shown(r, false))] }),
        ];
    }

    private static Group Made(string title, IEnumerable<MadeReportSaved> reports, Caller caller) =>
        new(title, [.. reports.Select(r => EntryOf(r, caller))]);

    private static Entry EntryOf(MadeReportSaved report, Caller caller)
    {
        var mine = report.MakerId == caller.UserId;
        var madeWith = mine && report.App is { } app ? ConnectedAppTitles.Of(app) : null;
        return new(ReportFinder.KeyOf(report.Id), report.Title, ReportFinder.MakerOf(report, caller), LayoutName(ReportLayout.Table), report.ShortName, madeWith, mine);
    }

    private static string LayoutName(ReportLayout layout) => layout switch
    {
        ReportLayout.Table => "table",
        ReportLayout.Weeks => "weeks",
        _ => throw new InvalidOperationException("Unknown layout: " + layout),
    };
}
