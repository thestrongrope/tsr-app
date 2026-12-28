using Tsr.Classes.Api;

namespace Tsr.Reporting.Api.Domain;

// A saved report as data: which columns it shows, what each figure counts and how the rows are ordered. Only records: ReportRunner reads them.

/// <summary>How a client draws a column's cells.</summary>
internal enum ColumnKind
{
    Text,
    Number,
    Percent,
    Date,

    /// <summary>One week: how many times the class was held, 0 for not held, null for no form.</summary>
    Week,
}

/// <summary>How a client draws a report. Another way of drawing needs another word: an app that does not know it leaves the report out.</summary>
internal enum ReportLayout
{
    /// <summary>Classes down, columns across.</summary>
    Table,

    /// <summary>As a table, with a column for each week of the period after the definition's own.</summary>
    Weeks,
}

/// <summary>A field of the class a column shows as it is. <see cref="Finding"/> is what the source says of the class, in words.</summary>
internal enum ClassField
{
    Code,
    Level,
    Teacher,
    Finding,
    City,
    Country,
}

/// <summary>A field of one item behind a figure.</summary>
internal enum DetailField
{
    Topic,
    McqSubject,
    Lesson,
    Name,
    Status,
    Date,
    Until,
    Days,
    Subject,
    Present,
    Marked,
    Reason,
    Minutes,
    HeldOn,
    Quran,
}

/// <summary>Whether a report has a period, and whether the reader chooses it.</summary>
internal enum PeriodKind
{
    None,
    Last28Days,
    LastCompletedWeek,
    LastFourWeeks,
}

internal abstract record ColumnValue;

internal sealed record FieldValue(ClassField Field) : ColumnValue;

/// <summary>The class's items whose status the column's <see cref="Behind"/> names, so the list behind a count cannot differ from it.</summary>
internal sealed record Count : ColumnValue;

/// <summary>One count column as a percentage of another, to one decimal; 0 when the whole is 0. Both are column keys.</summary>
internal sealed record PercentOf(string Part, string Whole) : ColumnValue;

/// <summary>The whole number the source worked out under the column's key, null when it has none; a figure that opens has as many items behind it.</summary>
internal sealed record Figure : ColumnValue;

/// <summary>The text or the date the source gives under the column's key, null when it has none.</summary>
internal sealed record Words : ColumnValue;

internal sealed record DetailColumn(string Key, string Label, DetailField Field);

/// <summary>What opens under a figure: the items with these statuses, in these columns.</summary>
internal sealed record Behind(IReadOnlyList<string> Statuses, IReadOnlyList<DetailColumn> Columns);

/// <summary>
/// <paramref name="Rule"/> is the figure's rule in one sentence (null for a field of the class); <paramref name="Behind"/> is null when no items open.
/// With <paramref name="OpensClasses"/> the classes of the row's group open.
/// </summary>
internal sealed record ReportColumn(string Key, string Label, ColumnKind Kind, ColumnValue Value, string? Rule, Behind? Behind = null, ReportWeek? Week = null, bool OpensClasses = false)
{
    public bool Opens => Behind is not null || OpensClasses;
}

/// <summary>The days of a week column.</summary>
internal sealed record ReportWeek(DateOnly From, DateOnly To);

/// <summary>
/// Rows are ordered by the column <paramref name="Order"/>, ascending, then in the source's order; null keeps the source's order.
/// With <paramref name="LevelsFromRows"/> the level choices are those of the report's rows; else every level the reader may see.
/// <paramref name="Made"/> is what someone chose, for a report that is not ready-made: it decides the rows.
/// <paramref name="ScreenRows"/> is the most rows of a screen where that is fewer than <see cref="ReportLimits"/> allows: the app draws every row at once.
/// </summary>
internal sealed record ReportDefinition(
    string Key, int Version, string Title, string Description, ClassReportSource Source, PeriodKind Period, IReadOnlyList<ReportColumn> Columns, string? Order, bool LevelsFromRows = false, ReportLayout Layout = ReportLayout.Table,
    int? ScreenRows = null, MadeReport? Made = null)
{
    private const string OnlyYours = "Only the classes you may see";

    /// <summary>What the report covers, and for a made report its conditions, grouping and order in words. The screen and the file both show it.</summary>
    public string ScopeNote => Made?.InWords() is { Length: > 0 } words ? OnlyYours + ". " + words : OnlyYours;

    /// <summary>Whether a row offers the message to the class's teacher.</summary>
    public bool HasMessage => ClassReports.HasMessage(Source);

    /// <summary>Whether the reader may choose the period.</summary>
    public bool PeriodCanChange => Period is PeriodKind.Last28Days or PeriodKind.LastFourWeeks;
}

/// <summary>A report as the reader's list shows it: <paramref name="Name"/> tells it apart from the old report beside it, <paramref name="Line"/> says what it answers.</summary>
internal sealed record ListedReport(ReportDefinition Definition, string Name, string Line);

/// <summary>A group of the reader's list.</summary>
internal sealed record ReportShelf(string Title, IReadOnlyList<ListedReport> Reports);
