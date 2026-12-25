namespace Tsr.Reporting.Api.Domain;

// A saved report as data: which columns it shows, what each figure counts and how the rows are ordered. Only records: ReportRunner reads them.

/// <summary>How a client draws a column's cells.</summary>
internal enum ColumnKind
{
    Text,
    Number,
    Percent,
}

/// <summary>A field of the class a column shows as it is.</summary>
internal enum ClassField
{
    Code,
    Level,
    Teacher,
}

/// <summary>A field of one MCQ behind a figure.</summary>
internal enum McqField
{
    Topic,
    Subject,
    Lesson,
    Name,
    Status,
}

internal abstract record ColumnValue;

internal sealed record FieldValue(ClassField Field) : ColumnValue;

/// <summary>Every row of the class.</summary>
internal sealed record CountAll : ColumnValue;

/// <summary>The rows of the class with this status.</summary>
internal sealed record CountStatus(string Status) : ColumnValue;

/// <summary>One count column as a percentage of another, to one decimal; 0 when the whole is 0. Both are column keys.</summary>
internal sealed record PercentOf(string Part, string Whole) : ColumnValue;

/// <summary><paramref name="Rule"/> is the figure's rule in one sentence (null for a field); <paramref name="Statuses"/> are the statuses of the rows behind a figure, empty when it has none.</summary>
internal sealed record ReportColumn(string Key, string Label, ColumnKind Kind, ColumnValue Value, string? Rule, IReadOnlyList<string> Statuses);

internal sealed record DetailColumn(string Key, string Label, McqField Field);

/// <summary>Rows are ordered by the column <paramref name="Order"/>, ascending, then in the dataset's class order.</summary>
internal sealed record ReportDefinition(
    string Key, int Version, string Title, string Description, IReadOnlyList<ReportColumn> Columns, string Order, IReadOnlyList<DetailColumn> DetailColumns);
