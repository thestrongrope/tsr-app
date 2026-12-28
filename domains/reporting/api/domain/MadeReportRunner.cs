using System.Globalization;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>Runs a made report over the classes the reader may see and their counts. No I/O.</summary>
internal static class MadeReportRunner
{
    // The classes a row is about, in class order, with their figures together.
    private sealed record Row(IReadOnlyList<ReportClass> Classes, IReadOnlyDictionary<string, object> Figures);

    /// <summary>The filters and the conditions on level, country and city choose the classes; they are grouped; the conditions on figures are checked on what a row shows; then the order, with empty cells last and ties in class order.</summary>
    public static IReadOnlyList<ReportLine> Lines(MadeReport report, ClassReportData data, ReportNarrowing by)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(by);
        var counts = CountsOf(data);
        var classes = data.InScope.Where(c => ReportRunner.Keeps(by, c) && report.Places.All(p => Is(p, c)));
        var rows = RowsOf(report, classes, counts).Where(r => report.Conditions.All(c => Holds(c, CellOf(c.Figure, r, report.GroupBy))));
        return [.. InOrder(report, rows, data).Select(r => LineOf(report, r))];
    }

    /// <summary>The classes of a group's line with one of its figures; for the number of classes there is no figure.</summary>
    public static IReadOnlyList<IReadOnlyList<object?>> ClassesBehind(ReportLine group, ReportColumn figure, ClassReportData data)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(figure);
        ArgumentNullException.ThrowIfNull(data);
        var counts = CountsOf(data);
        return [.. group.Classes.Select(c => (IReadOnlyList<object?>)(figure.Key == FigureCatalog.Classes
            ? [c.Code, c.Level, c.Teacher]
            : [c.Code, c.Level, c.Teacher, counts[c.Id].Figures().GetValueOrDefault(figure.Key)]))];
    }

    private static Dictionary<int, ClassCounts> CountsOf(ClassReportData data) => data.Listed.ToDictionary(l => l.ClassId, l => l.Counts!);

    private static IEnumerable<Row> RowsOf(MadeReport report, IEnumerable<ReportClass> classes, Dictionary<int, ClassCounts> counts) => report.GroupBy is not { } group
        ? classes.Select(c => new Row([c], counts[c.Id].Figures()))
        : classes.GroupBy(c => GroupOf(group.Key, c)).Select(g => new Row([.. g], ClassCounts.Sum([.. g.Select(c => counts[c.Id])]).Figures()));

    // A teacher is one member, not one name; a city is one of its country. A class without the value is in the group without a name.
    private static (int Teacher, string Name, string Country) GroupOf(string key, ReportClass of) => key switch
    {
        "teacher" => of.Teacher is null ? (0, string.Empty, string.Empty) : (of.TeacherToken ?? 0, of.Teacher, string.Empty),
        "level" => (0, of.Level, string.Empty),
        "country" => (0, Same(of.Country), string.Empty),
        "city" => Same(of.City).Length == 0 ? (0, string.Empty, string.Empty) : (0, Same(of.City), Same(of.Country)),
        _ => throw new InvalidOperationException("Unknown grouping: " + key),
    };

    private static string Same(string? place) => place?.Trim().ToUpperInvariant() ?? string.Empty;

    private static bool Is(PlaceCondition condition, ReportClass of)
    {
        var value = condition.Field.Key switch
        {
            "level" => of.Level,
            "country" => of.Country,
            "city" => of.City,
            _ => throw new InvalidOperationException("Unknown condition: " + condition.Field.Key),
        };
        return value is not null && condition.OneOf.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    // Nothing to count meets no condition.
    private static bool Holds(FigureCondition condition, object? cell) => cell is not null && condition.Is switch
    {
        Comparison.AtLeast => NumberOf(cell) >= condition.Value,
        Comparison.AtMost => NumberOf(cell) <= condition.Value,
        _ => NumberOf(cell) == condition.Value,
    };

    private static decimal NumberOf(object cell) => cell is PhpFloat number ? (decimal)number.Value : Convert.ToDecimal(cell, CultureInfo.InvariantCulture);

    private static IEnumerable<Row> InOrder(MadeReport report, IEnumerable<Row> rows, ClassReportData data)
    {
        if (report.OrderBy is not { } column)
        {
            return rows;
        }

        // Both sorts are stable, and the rows come in class order.
        var emptyLast = rows.Select(r => (Row: r, Cell: CellOf(column, r, report.GroupBy))).OrderBy(r => r.Cell is null);
        if (column.Kind == ColumnKind.Text && column.Key != "level")
        {
            return Sorted(r => r.Cell as string, StringComparer.OrdinalIgnoreCase);
        }

        var levels = data.InScope.Select(c => c.Level).Distinct().ToList();
        return Sorted(r => r.Cell switch { null => 0, string level => levels.IndexOf(level), { } number => NumberOf(number) }, Comparer<decimal>.Default);

        IEnumerable<Row> Sorted<T>(Func<(Row Row, object? Cell), T> by, IComparer<T> comparer) =>
            (report.Descending ? emptyLast.ThenByDescending(by, comparer) : emptyLast.ThenBy(by, comparer)).Select(r => r.Row);
    }

    private static ReportLine LineOf(MadeReport report, Row row)
    {
        var first = row.Classes[0];
        return new ReportLine(first.Id, first.Code, first.Level, first.Teacher, first.Location, first.City, first.Country, [.. report.Columns.Select(c => CellOf(c, row, report.GroupBy))], null, false, row.Classes);
    }

    private static object? CellOf(ReportColumn column, Row row, ReportColumn? group) => column.Value switch
    {
        FieldValue field when group is not null && field.Field == ClassField.City => CityOf(row.Classes[0]),
        FieldValue field => ReportRunner.FieldOf(field.Field, row.Classes[0]),
        Figure when column.Key == FigureCatalog.Classes => row.Classes.Count,
        Figure => row.Figures.GetValueOrDefault(column.Key),
        _ => throw new InvalidOperationException("Unknown column value: " + column.Value.GetType().Name),
    };

    private static string? CityOf(ReportClass of)
    {
        var city = ReportRunner.PlaceOf(of.City);
        var country = ReportRunner.PlaceOf(of.Country);
        return city is null || country is null ? city : $"{city}, {country}";
    }
}
