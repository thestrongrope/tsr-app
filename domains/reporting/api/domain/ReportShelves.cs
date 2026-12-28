using Npgsql;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>The reports a reader has, by group and in order: their own, those shared by others, then the ready-made ones. The app's list and the connector's.</summary>
internal static class ReportShelves
{
    public const string SharedByStaff = "Shared by staff";

    // A tool's answer has no layout.
    internal sealed record Entry(
        string Key, string Title, string Description, [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Layout)
    {
        /// <summary>The entry without its layout, and without the name of who made another's report.</summary>
        public static Entry ForTool(Entry entry, bool anothers) => entry with { Layout = null, Description = anothers ? SharedByStaff : entry.Description };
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
        new(title, [.. reports.Select(r => new Entry(ReportFinder.KeyOf(r.Id), r.Title, ReportFinder.MakerOf(r, caller), LayoutName(ReportLayout.Table)))]);

    private static string LayoutName(ReportLayout layout) => layout switch
    {
        ReportLayout.Table => "table",
        ReportLayout.Weeks => "weeks",
        _ => throw new InvalidOperationException("Unknown layout: " + layout),
    };
}
