namespace Tsr.Reporting.Api.Domain;

// The shapes a client draws, shared by the screen and the rows behind a figure. A cell is a text, a whole number, a one-decimal number or null.

internal sealed record ColumnAnswer(string Key, string Label, string Kind, string? Rule, bool Opens)
{
    public static ColumnAnswer Of(ReportColumn column) =>
        new(column.Key, column.Label, KindName(column.Kind), column.Rule, column.Behind is not null);

    public static string KindName(ColumnKind kind) => kind switch
    {
        ColumnKind.Text => "text",
        ColumnKind.Number => "number",
        ColumnKind.Percent => "percent",
        ColumnKind.Date => "date",
        _ => throw new InvalidOperationException("Unknown column kind: " + kind),
    };
}
