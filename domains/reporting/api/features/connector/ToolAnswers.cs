using System.Text.Json.Serialization;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;

namespace Tsr.Reporting.Api.Features.Connector;

// What the tools answer: only what is named here is written. Never who opened a message or a teacher's token. A member's name, number and contact details are only in the answers of the lookups and, without contact details, of student_attendance and student_record.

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
    StudentPeriod Period, string Counts, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Class, IReadOnlyList<ToolStudent> Students,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ToolDate>? Dates, int Total, int? NextOffset);

internal sealed record ToolMatch(string Name, int Number, string Class);

/// <summary>A name or number that several enrolments match.</summary>
internal sealed record WhichAnswer(string Question, IReadOnlyList<ToolMatch> Matches, int More);

/// <summary>The student of a record.</summary>
internal sealed record RecordStudent(string Name, int Number, string Class, string Level);

/// <summary><paramref name="Percentage"/> is left out, never 0, when no attendance is recorded.</summary>
internal sealed record AttendancePart(
    int Sessions, int Present, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Percentage,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note, IReadOnlyList<ToolDate> Dates);

/// <summary>A standard MCQ and whether the student answered it; never a question, an option or the answer chosen.</summary>
internal sealed record ToolRecordMcq(string Name, string Topic, string PublishedOn, bool Answered, int Correct, int Questions);

internal sealed record McqPart(
    int Published, int Answered, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? AnsweredPercentage, int Correct, int Questions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Score, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note,
    IReadOnlyList<ToolRecordMcq> Rows);

internal sealed record ToolRecited(string Date, string Class, int Recitation);

internal sealed record RecitationPart(
    int Total, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ToolRecited>? Dates);

/// <summary>One student's record. <paramref name="Question"/> is the number it was kept under; <paramref name="Key"/> and <paramref name="Saved"/> are of a saved one run again.</summary>
internal sealed record RecordAnswer(
    StudentPeriod Period, string Counts, RecordStudent Student,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AttendancePart? Attendance,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] McqPart? Mcqs,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RecitationPart? Recitation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Question = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Key = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Saved = null);

/// <summary>What the people lookup was asked, with the spellings a city or country matched.</summary>
internal sealed record PeopleMatched(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Number,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Phone,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Class,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Teacher,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? City,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Country,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Gender,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Role,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Cities,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Countries);

internal sealed record ToolPersonClass(string Code, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Level, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Teacher, string As);

/// <summary>A person found. A detail the member is not shown has no key.</summary>
internal sealed record ToolPerson(
    string Name, int Number, IReadOnlyList<string> Roles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? City,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Country,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Email,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Phone,
    IReadOnlyList<ToolPersonClass> Classes, IReadOnlyList<ToolPersonClass> ClassesBefore);

internal sealed record PeopleAnswer(PeopleMatched Matched, IReadOnlyList<ToolPerson> People, int Total, int? NextOffset);

internal sealed record ClassMatched(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Teacher,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Gender,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? City,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Country,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Address,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Weekday,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosedFrom,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClosedTo,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Cities,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Countries);

internal sealed record ToolClosing(string On, string How, string Why);

internal sealed record ToolClass(
    string Code, string Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Teacher,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? City,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Country,
    IReadOnlyList<string> Times,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Students,
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ToolClosing? Closed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ToolClassDetails? Details);

/// <summary>What a super admin is told of a class, with the names a change of classes takes.</summary>
internal sealed record ToolClassDetails(
    [property: JsonPropertyName("class_id")] int ClassId,
    [property: JsonPropertyName("teacher_number"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? TeacherNumber,
    [property: JsonPropertyName("start_date"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StartDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Language,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Format,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Location,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Address,
    IReadOnlyList<string> Tags,
    IReadOnlyList<ClassTime> Times);

/// <summary><paramref name="State"/> is what was looked in: active unless asked otherwise.</summary>
internal sealed record ClassesAnswer(ClassMatched Matched, string State, IReadOnlyList<ToolClass> Classes, int Total, int? NextOffset);

/// <summary>What the MCQ lookup was asked.</summary>
internal sealed record McqMatched(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Subject,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Topic,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Lesson,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Language,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Class,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PublishedFrom,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PublishedTo);

/// <summary>A standard MCQ or a class's own quiz; never a question, an option or an answer.</summary>
internal sealed record ToolMcq(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Code,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Topic,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Subject,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Lesson,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Language,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Own,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Published,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PublishedOn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Deactivated);

internal sealed record McqsAnswer(McqMatched Matched, IReadOnlyList<ToolMcq> Mcqs, int Total, int? NextOffset);

/// <summary>What the propose and make tools answer. <paramref name="Made"/> and <paramref name="Why"/> are of making; <paramref name="Proposal"/> is the number to make, and <paramref name="Confirm"/> the text a change of feedback is made with.</summary>
internal sealed record ProposalAnswer(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Made,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Why,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Proposal,
    IReadOnlyList<string> Lines, string Notice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Confirm,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Next);
