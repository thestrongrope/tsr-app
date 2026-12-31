using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>The reports a reader has, by group and in order: their own, those shared by others, then the ready-made ones. The app's list and the connector's.</summary>
internal static class ReportShelves
{
    public const string SharedByStaff = "Shared by staff";

    // More than a person has: every entry of the history is looked at.
    private const int MostEntries = 20000;

    // A tool's answer has no layout. Only a made report has a short name and Mine; MadeWith, the AI app it was saved through, is for its maker.
    internal sealed record Entry(
        string Key, string Title, string Description,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Layout,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ShortName = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MadeWith = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Mine = null,
        // Of the reader's own made reports only; there a lastRunAt of JSON null is written, for one never run.
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? LastRunAt = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Times = null)
    {
        /// <summary>The entry with what a tool gives: no layout, and not the name of who made another's report.</summary>
        public static Entry ForTool(Entry entry, bool anothers) =>
            entry with { Layout = null, MadeWith = null, Mine = null, LastRunAt = null, Times = null, Description = anothers ? SharedByStaff : entry.Description };
    }

    internal sealed record Group(string Title, IReadOnlyList<Entry> Reports);

    private static readonly IReadOnlyList<Group> Ready =
        [.. ReportCatalog.Shelves.Select(s => new Group(s.Title, [.. s.Reports.Select(r => new Entry(r.Definition.Key, r.Name, r.Line, LayoutName(r.Definition.Layout)))]))];

    /// <summary><paramref name="shown"/> gets each entry and whether another member made it.</summary>
    public static async Task<IReadOnlyList<Group>> ListAsync(NpgsqlDataSource db, Caller caller, Func<Entry, bool, Entry> shown, CancellationToken ct)
    {
        var saved = (await MadeReports.ListAsync(db, caller.UserId, ct)).ToLookup(r => r.MakerId == caller.UserId);
        var runs = saved[true].Any()
            ? (await ReportHistory.EntriesAsync(db, caller.UserId, MostEntries, ct)).ToDictionary(e => e.Key)
            : [];
        List<Group> made = [Made("My reports", saved[true], caller, runs), Made(SharedByStaff, saved[false], caller, runs)];
        return
        [
            .. made.Where(g => g.Reports.Count > 0).Select(g => g with { Reports = [.. g.Reports.Select(r => shown(r, g.Title == SharedByStaff))] }),
            .. Ready.Select(g => g with { Reports = [.. g.Reports.Select(r => shown(r, false))] }),
        ];
    }

    private static Group Made(string title, IEnumerable<MadeReportSaved> reports, Caller caller, Dictionary<string, ReportHistoryItem> runs) =>
        new(title, [.. reports.Select(r => r.MakerId == caller.UserId ? WithRuns(EntryOf(r, caller), runs.GetValueOrDefault(ReportFinder.KeyOf(r.Id))) : EntryOf(r, caller))]);

    private static Entry WithRuns(Entry entry, ReportHistoryItem? runs) => entry with
    {
        LastRunAt = JsonSerializer.SerializeToElement(runs is null ? null : ReportRunning.Stamp(runs.LastRunAt), ReportingJson.Answers.String!),
        Times = runs?.Times ?? 0,
    };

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
