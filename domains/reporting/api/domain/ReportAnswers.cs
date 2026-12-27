using System.Text.Json.Serialization;

namespace Tsr.Reporting.Api.Domain;

// The shapes a client draws, shared by the screen and the rows behind a figure. A cell is a text, a whole number, a one-decimal number or null.

// Only a week column has days.
internal sealed record ColumnAnswer(
    string Key, string Label, string Kind, string? Rule, bool Opens,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? From = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? To = null)
{
    public static ColumnAnswer Of(ReportColumn column) =>
        new(column.Key, column.Label, KindName(column.Kind), column.Rule, column.Behind is not null, column.Week is { } from ? ReportRunner.Day(from.From) : null, column.Week is { } to ? ReportRunner.Day(to.To) : null);

    public static string KindName(ColumnKind kind) => kind switch
    {
        ColumnKind.Text => "text",
        ColumnKind.Number => "number",
        ColumnKind.Percent => "percent",
        ColumnKind.Date => "date",
        ColumnKind.Week => "week",
        _ => throw new InvalidOperationException("Unknown column kind: " + kind),
    };
}
