using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>One class of a run report. <paramref name="Cells"/> are in the definition's column order: text (or null), whole numbers and one-decimal numbers.</summary>
internal sealed record ReportLine(int ClassId, string ClassCode, string Level, string? Teacher, string Location, IReadOnlyList<object?> Cells);

/// <summary>Every line in the report's order, and the levels in the order they appear.</summary>
internal sealed record ReportTable(IReadOnlyList<string> Levels, IReadOnlyList<ReportLine> Lines);

/// <summary>Runs a definition over the dataset's rows: counts, percentages, order and filters. No I/O.</summary>
internal static class ReportRunner
{
    public static ReportTable Run(ReportDefinition definition, IReadOnlyList<McqSyllabusRow> rows)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(rows);
        var order = IndexOf(definition, definition.Order);
        // The rounded percentage decides, then the class order, as the MCQ adherence report does.
        var lines = rows
            .GroupBy(r => r.ClassId)
            .Select(ofClass => (Order: ofClass.First().ClassOrder, Line: ToLine(definition, [.. ofClass])))
            .OrderBy(l => ((PhpFloat)l.Line.Cells[order]!).Value)
            .ThenBy(l => l.Order)
            .Select(l => l.Line)
            .ToList();
        return new ReportTable([.. lines.Select(l => l.Level).Distinct()], lines);
    }

    /// <summary>The lines of the level (null: every level) whose class code or teacher contains the search text (null: all), ignoring case.</summary>
    public static IReadOnlyList<ReportLine> Filter(ReportTable table, string? level, string? search)
    {
        ArgumentNullException.ThrowIfNull(table);
        return [.. table.Lines.Where(l => (level is null || string.Equals(l.Level, level, StringComparison.OrdinalIgnoreCase)) && Matches(l, search))];
    }

    /// <summary>The rows of one class that a figure counts.</summary>
    public static IReadOnlyList<McqSyllabusRow> Behind(ReportColumn column, IReadOnlyList<McqSyllabusRow> rows, int classId)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(rows);
        return [.. rows.Where(r => r.ClassId == classId && column.Statuses.Contains(r.Status))];
    }

    private static bool Matches(ReportLine line, string? search) =>
        search is null
        || line.ClassCode.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (line.Teacher?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false);

    private static int IndexOf(ReportDefinition definition, string key) =>
        definition.Columns.Select(c => c.Key).ToList().IndexOf(key);

    // Fields and counts first, then the percentages, which are of two counts.
    private static ReportLine ToLine(ReportDefinition definition, IReadOnlyList<McqSyllabusRow> rows)
    {
        var first = rows[0];
        var cells = definition.Columns.Select(c => CellOf(c.Value, rows)).ToArray();
        for (var i = 0; i < cells.Length; i++)
        {
            if (definition.Columns[i].Value is PercentOf percent)
            {
                cells[i] = Percent((int)cells[IndexOf(definition, percent.Part)]!, (int)cells[IndexOf(definition, percent.Whole)]!);
            }
        }

        return new ReportLine(first.ClassId, first.ClassCode, first.Level, first.Teacher, first.Location, cells);
    }

    private static object? CellOf(ColumnValue value, IReadOnlyList<McqSyllabusRow> rows) => value switch
    {
        FieldValue { Field: ClassField.Code } => rows[0].ClassCode,
        FieldValue { Field: ClassField.Level } => rows[0].Level,
        FieldValue { Field: ClassField.Teacher } => rows[0].Teacher,
        CountAll => rows.Count,
        CountStatus count => rows.Count(r => r.Status == count.Status),
        PercentOf => null,
        _ => throw new InvalidOperationException("Unknown column value: " + value.GetType().Name),
    };

    // As the MCQ adherence report: one decimal, half away from zero.
    private static PhpFloat Percent(int part, int whole) => whole <= 0 ? new PhpFloat(0) : PhpFloat.Round(part * 100m / whole, 1);
}
