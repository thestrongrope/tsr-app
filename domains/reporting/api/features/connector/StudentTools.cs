using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Tsr.Classes.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The one tool that names students (REP-R108 to R117). Whose attendance, and every rule of it, is classes'; here is the shape of the answer.
/// Nothing is kept of a question, and a student's name goes to no log and no record.
/// </summary>
internal static class StudentTools
{
    public const string Name = "student_attendance";

    private const string NeitherGiven = "Give a class or a student's name: students are never listed across classes";
    private const string BadName = "The argument student must be 2 to 100 characters";
    private const string NoClass = "Class not found";
    private const string NoStudent = "No student of that name in the classes you may see";
    private const string SameName = "Students of that name in that class cannot be told apart here: open the report in TSR";
    private const string SomeSameName = "Some share a name and a class and cannot be told apart here: open the report in TSR";
    private const string NoneRecorded = "no attendance recorded";
    private const int LongestName = 100;
    private const int MostNames = 10;
    private const int MostRows = 200;

    public const string Counts =
        "A session is one held class session in which the student was marked present or absent. A class not held, and a session with no mark for the student, are not counted. "
        + "The percentage is present out of sessions.";

    public static async Task<ToolOutcome> RunAsync(ToolCall call)
    {
        var (code, name) = (call.Arguments.Text("class")?.Trim(), call.Arguments.Text("student")?.Trim());
        var (from, to, offset) = (call.Arguments.Text("from"), call.Arguments.Text("to"), call.Arguments.Offset());
        if ((call.Arguments.Refusal ?? Unfit(code, name)) is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var result = await call.Context.RequestServices.GetRequiredService<ClassReports>().AttendanceAsync(call.Caller, new AttendanceAsk(code, name, from, to), call.Ct);
        if (result.Data is not { } data)
        {
            return ToolOutcome.Refused(result.Refusal!);
        }

        if (name is null)
        {
            return Answered(data, offset, searched: false);
        }

        return data.Students.Count switch
        {
            0 => ToolOutcome.Refused(NoStudent),
            1 => Answered(data, offset, searched: true),
            _ => Which(data),
        };
    }

    // A control character is no part of a name or a class code, and the database takes no NUL.
    private static string? Unfit(string? code, string? name)
    {
        if (code is null && name is null)
        {
            return NeitherGiven;
        }

        if (name is not null && (name.Length is < 2 or > LongestName || name.Any(char.IsControl)))
        {
            return BadName;
        }

        return code is not null && code.Any(char.IsControl) ? NoClass : null;
    }

    private static ToolOutcome Answered(AttendanceData data, int offset, bool searched)
    {
        var one = searched ? data.Students[0] : null;
        var total = data.Days?.Count ?? data.Students.Count;
        var students = data.Days is null ? data.Students.Skip(offset).Take(MostRows) : data.Students;
        var answer = new StudentAnswer(
            new StudentPeriod(data.From, data.To), Counts, data.Class ?? one?.Class, [.. students.Select(Of)],
            data.Days is null ? null : [.. data.Days.Skip(offset).Take(MostRows).Select(d => new ToolDate(d.Date, d.Present))],
            total, (long)offset + MostRows < total ? offset + MostRows : null);
        return new ToolOutcome(
            JsonSerializer.Serialize(answer, ReportingJson.Answers.StudentAnswer), false, Searched: searched, Rows: answer.Students.Count, ClassId: data.ClassId ?? one?.ClassId);
    }

    // Names and class codes only, so that the person can say which; no figures.
    private static ToolOutcome Which(AttendanceData data)
    {
        var distinct = data.Students.Select(s => (s.Name.ToUpperInvariant(), s.ClassId)).Distinct().Count();
        if (distinct == 1)
        {
            return ToolOutcome.Refused(SameName);
        }

        var named = data.Students.Take(MostNames).Select(s => new ToolMatch(s.Name, s.Class)).ToList();
        var answer = new WhichAnswer("Which one?", named, data.Students.Count - named.Count, distinct < data.Students.Count ? SomeSameName : null);
        return new ToolOutcome(JsonSerializer.Serialize(answer, ReportingJson.Answers.WhichAnswer), false, Searched: true, Rows: named.Count, ClassId: data.ClassId);
    }

    private static ToolStudent Of(AttendedStudent student) => new(
        student.Name, student.Class, student.Sessions, student.Present, student.Sessions - student.Present, student.Percentage, student.Sessions == 0 ? NoneRecorded : null);
}
