using System.Text.Json.Serialization;
using Tsr.Reporting.Api.Domain;

namespace Tsr.Reporting.Api.Features.Connector;

// What the tools answer. Never a phone number, an email, a member number, who opened a message or a teacher's token, and a student's name only in the answers of student_attendance: only what is named here is written.

internal sealed record ToolColumn(string Key, string Label, string Kind, string Meaning, bool Opens)
{
    public static ToolColumn Of(ReportColumn column) => new(
        column.Key, column.Label, ColumnAnswer.KindName(column.Kind),
        column.Rule ?? (column.Week is null ? column.Label + " of the row." : "How many times the class was held in these days: 0 when it was not held, empty when there is no form."),
        column.Opens);

    public static ToolColumn Of(ColumnAnswer column) => new(column.Key, column.Label, column.Kind, column.Rule ?? column.Label + " of each item listed.", false);
}

/// <summary>A row of a report; <paramref name="Row"/> is what open_figure takes.</summary>
internal sealed record ToolRow(int Row, IReadOnlyList<object?> Cells);

/// <summary>The filters in force and the choices the reader has.</summary>
internal sealed record ToolFilters(
    int Gender, IReadOnlyList<int> GenderChoices, string? Level, IReadOnlyList<string> Levels, string? Country, IReadOnlyList<string> Countries, string? City, IReadOnlyList<string> Cities, string? Search);

/// <summary>The filters applied to what a figure counts.</summary>
internal sealed record AppliedFilters(int Gender, string? Level, string? Country, string? City, string? Search);

internal sealed record ToolFigure(string Key, string Label, string Meaning);

internal sealed record TableAnswer(
    string Title, string Description, ReportRunning.PeriodFilter? Period, ToolFilters Filters, string Conditions, IReadOnlyList<ToolColumn> Columns, IReadOnlyList<ToolRow> Rows, int TotalRows, int? NextOffset,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Question = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Key = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Saved = null);

/// <summary>What save_question answers.</summary>
internal sealed record KeptAnswer(string Key, string ShortName, string Title, string Note);

internal sealed record FigureRowsAnswer(
    string Title, string Report, ToolFigure Figure, ReportRunning.PeriodFilter? Period, AppliedFilters Filters, string Conditions, IReadOnlyList<ToolColumn> Columns,
    IReadOnlyList<DetailRow> Rows, int TotalRows, int? NextOffset);

internal sealed record ReportsAnswer(IReadOnlyList<ReportShelves.Group> Groups, bool CanAsk);

internal sealed record StudentPeriod(string From, string To);

/// <summary><paramref name="Percentage"/> is written as null when there is no attendance, never as 0.</summary>
internal sealed record ToolStudent(
    string Name, string Class, int Sessions, int Present, int Absent, int? Percentage, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note);

internal sealed record ToolDate(string Date, bool Present);

/// <summary>The attendance of a class's students, or of one student with the dates.</summary>
internal sealed record StudentAnswer(
    StudentPeriod Period, string Counts, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Class, int LeftOut, IReadOnlyList<ToolStudent> Students,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ToolDate>? Dates, int Total, int? NextOffset);

internal sealed record ToolMatch(string Name, string Class);

/// <summary>A name that several students match.</summary>
internal sealed record WhichAnswer(
    string Question, IReadOnlyList<ToolMatch> Matches, int More, int LeftOut, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note);
