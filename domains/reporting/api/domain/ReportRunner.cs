using System.Globalization;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>One line of a run report, of the class <paramref name="ClassId"/>; <paramref name="Classes"/> are every class it is about (more than one for a teacher). <paramref name="Cells"/> are in the definition's column order: text (or null), whole numbers and one-decimal numbers.</summary>
internal sealed record ReportLine(
    int ClassId, string ClassCode, string Level, string? Teacher, string Location, string? City, string? Country, IReadOnlyList<object?> Cells, int? TeacherToken, bool CanMessage,
    IReadOnlyList<ReportClass> Classes);

/// <summary>Every line in the report's order, and the choices of level, country and city.</summary>
internal sealed record ReportTable(IReadOnlyList<string> Levels, IReadOnlyList<string> Countries, IReadOnlyList<string> Cities, IReadOnlyList<ReportLine> Lines);

/// <summary>What a reader narrows the lines to; null is every one.</summary>
internal sealed record ReportNarrowing(string? Level, string? Search, string? Country, string? City);

/// <summary>Runs a definition over a source's data: counts, percentages, order and filters. No I/O.</summary>
internal static class ReportRunner
{
    public static ReportTable Run(ReportDefinition definition, ClassReportData data)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(data);
        var classes = data.InScope.ToDictionary(c => c.Id);
        var items = data.Items.ToLookup(i => i.ClassId);
        var lines = data.Listed.Select(l => ToLine(definition, [.. (l.Classes ?? [l.ClassId]).Select(id => classes[id])], l, [.. items[l.ClassId]])).ToList();
        if (definition.Order is not null)
        {
            // Stable: the rounded figure decides, then the source's order, as the MCQ adherence report does.
            var order = IndexOf(definition, definition.Order);
            lines = [.. lines.OrderBy(l => ((PhpFloat)l.Cells[order]!).Value)];
        }

        var levels = definition.LevelsFromRows ? lines.Select(l => l.Level) : data.InScope.Select(c => c.Level);
        var countries = Places(data.InScope.Select(c => c.Country));
        return new ReportTable([.. levels.Distinct()], countries, Places(data.InScope.Select(c => c.City)), lines);
    }

    /// <summary>The definition with its columns as this run shows them: a report by weeks gets one for each week of the period (the period is whole weeks, Sunday to Saturday).</summary>
    public static ReportDefinition For(ReportDefinition definition, ClassReportData data)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(data);
        if (definition.Layout != ReportLayout.Weeks || data is not { From: { } from, To: { } to })
        {
            return definition;
        }

        var starts = Enumerable.Range(0, ((to.DayNumber - from.DayNumber) / 7) + 1).Select(i => from.DayNumber + (7 * i));
        var weeks = starts.Select(start => WeekColumn(new ReportWeek(DateOnly.FromDayNumber(start), DateOnly.FromDayNumber(Math.Min(start + 6, to.DayNumber)))));
        return definition with { Columns = [.. definition.Columns, .. weeks] };
    }

    private static ReportColumn WeekColumn(ReportWeek week) => new(
        Day(week.From), week.From.ToString("d MMM", CultureInfo.InvariantCulture) + " to " + week.To.ToString("d MMM yyyy", CultureInfo.InvariantCulture), ColumnKind.Week, new Figure(), null, null, week);

    /// <summary>The lines with a class of the level, the country and the city whose code or teacher contains the search text, ignoring case.</summary>
    public static IReadOnlyList<ReportLine> Filter(ReportTable table, ReportNarrowing by)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(by);
        return [.. table.Lines.Where(l => l.Classes.Any(c => Is(by.Level, c.Level) && Is(by.Country, c.Country) && Is(by.City, c.City) && Matches(c, by.Search)))];
    }

    private static bool Is(string? asked, string? of) => asked is null || string.Equals(of?.Trim(), asked, StringComparison.OrdinalIgnoreCase);

    // Trimmed, once each ignoring case, in the first spelling of the class order; a blank place is no choice.
    private static List<string> Places(IEnumerable<string?> places) =>
        [.. places.Select(p => p?.Trim() ?? string.Empty).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The items of one class that a figure lists.</summary>
    public static IReadOnlyList<ReportItem> Behind(Behind behind, IReadOnlyList<ReportItem> items, int classId)
    {
        ArgumentNullException.ThrowIfNull(behind);
        ArgumentNullException.ThrowIfNull(items);
        return [.. items.Where(i => i.ClassId == classId && behind.Statuses.Contains(i.Status))];
    }

    /// <summary>A date as a cell gives it, 'YYYY-MM-DD'.</summary>
    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static bool Matches(ReportClass of, string? search) =>
        search is null
        || of.Code.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (of.Teacher?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false);

    private static int IndexOf(ReportDefinition definition, string key) =>
        definition.Columns.Select(c => c.Key).ToList().IndexOf(key);

    // Fields and counts first, then the percentages, which are of two counts.
    private static ReportLine ToLine(ReportDefinition definition, IReadOnlyList<ReportClass> about, ListedClass listed, IReadOnlyList<ReportItem> items)
    {
        var of = about[0];
        var cells = definition.Columns.Select(c => CellOf(c, of, listed, items)).ToArray();
        for (var i = 0; i < cells.Length; i++)
        {
            if (definition.Columns[i].Value is PercentOf percent)
            {
                cells[i] = Percent((int)cells[IndexOf(definition, percent.Part)]!, (int)cells[IndexOf(definition, percent.Whole)]!);
            }
        }

        return new ReportLine(of.Id, of.Code, of.Level, of.Teacher, of.Location, of.City, of.Country, cells, of.TeacherToken, of.CanMessage, about);
    }

    private static object? CellOf(ReportColumn column, ReportClass of, ListedClass listed, IReadOnlyList<ReportItem> items) => column.Value switch
    {
        FieldValue { Field: ClassField.Code } => of.Code,
        FieldValue { Field: ClassField.Level } => of.Level,
        FieldValue { Field: ClassField.Teacher } => of.Teacher,
        FieldValue { Field: ClassField.Finding } => listed.Finding,
        Count => items.Count(i => column.Behind!.Statuses.Contains(i.Status)),
        Figure => listed.Figures!.TryGetValue(column.Key, out var figure) ? figure : null,
        Words => listed.Words!.GetValueOrDefault(column.Key),
        PercentOf => null,
        _ => throw new InvalidOperationException("Unknown column value: " + column.Value.GetType().Name),
    };

    // As the MCQ adherence report: one decimal, half away from zero.
    private static PhpFloat Percent(int part, int whole) => whole <= 0 ? new PhpFloat(0) : PhpFloat.Round(part * 100m / whole, 1);
}
