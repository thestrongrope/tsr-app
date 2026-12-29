using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The attendance of students (REP-R108 to R116, R128) and one student's record (REP-R132 to R144). Whose figures, and every rule of them, is classes'; here is the shape of the answer and what is kept.
/// A question about one student is kept by member number; a student's name goes to no log and no record.
/// </summary>
internal static class StudentTools
{
    public const string Name = "student_attendance";
    public const string Record = "student_record";

    private const string NeitherGiven = "Give a class or a student's name: students are never listed across classes";
    private const string BadName = "The argument student must be 2 to 100 characters";
    private const string NoClass = "Class not found";
    private const string NoStudent = "No student of that name in the classes you may see";
    private const string NoNumber = "No student of that number in the classes you may see";
    private const string NoneRecorded = "no attendance recorded";
    private const string NoMcqPublished = "no MCQ published";
    private const string NoRecitation = "no recitation recorded";
    private const string RecitationLeftOut = "The recitation dates are left out: some of it was given in a class you may not open";
    private const string NoMarks = "MCQs and recitation are shown only for a period in which attendance was recorded";
    private const string NoOne = "Give a student's name or member number: a record is of one student";
    private const string BadParts = "The argument parts must list attendance, mcqs or recitation";
    private const int LongestName = 100;
    private const int MostNames = 10;
    private const int MostRows = 200;

    public const string Counts =
        "A session is one held class session in which the student was marked present or absent. A class not held, and a session with no mark for the student, are not counted. "
        + "The percentage is present out of sessions.";

    private const string RecordCounts =
        Counts + " MCQs are the class's standard MCQs published in the period: the answered percentage is answered out of published, and the score is correct answers out of all their questions. "
        + "Recitation is the student's total in the period, as the student performance report counts it.";

    public static async Task<ToolOutcome> RunAsync(ToolCall call)
    {
        var (code, name) = (call.Arguments.Text("class")?.Trim(), call.Arguments.Text("student")?.Trim());
        var number = call.Arguments.Whole("number", "The argument number must be a member number", 1);
        var (from, to, offset) = (call.Arguments.Text("from"), call.Arguments.Text("to"), call.Arguments.Offset());
        if ((call.Arguments.Refusal ?? Unfit(code, name, number)) is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var result = await call.Context.RequestServices.GetRequiredService<ClassReports>().AttendanceAsync(call.Caller, new AttendanceAsk(code, name, number, from, to), call.Ct);
        if (result.Data is not { } data)
        {
            return ToolOutcome.Refused(result.Refusal!);
        }

        if (name is null && number is null)
        {
            return Answered(data, offset, searched: false);
        }

        switch (data.Students.Count)
        {
            case 0:
                return ToolOutcome.Refused(number is null ? NoStudent : NoNumber);
            case > 1:
                return Which(data.Students, data.ClassId);
        }

        var one = data.Students[0];
        if (offset == 0)
        {
            await KeepAsync(call, new StudentQuestion(one.Number, one.ClassId, [StudentQuestion.Attendance]), from is null ? null : data.From, to is null ? null : data.To);
        }

        return Answered(data, offset, searched: true);
    }

    public static async Task<ToolOutcome> RunRecordAsync(ToolCall call)
    {
        var (code, name) = (call.Arguments.Text("class")?.Trim(), call.Arguments.Text("student")?.Trim());
        var number = call.Arguments.Whole("number", "The argument number must be a member number", 1);
        var (from, to, offset) = (call.Arguments.Text("from"), call.Arguments.Text("to"), call.Arguments.Offset());
        var parts = PartsOf(call.Arguments);
        if ((call.Arguments.Refusal ?? (name is null && number is null ? NoOne : Unfit(code, name, number))) is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var (record, instead) = await FindAsync(call, new RecordAsk(code, null, name, number, from, to));
        if (record is null)
        {
            return instead!;
        }

        var answer = AnswerOf(record, parts, offset);
        if (offset == 0)
        {
            var question = new StudentQuestion(record.Number, record.ClassId, parts);
            answer = answer with { Question = await KeepAsync(call, question, from is null ? null : record.From, to is null ? null : record.To) };
        }

        return OutcomeOf(answer, record.ClassId);
    }

    /// <summary>A kept question run again, with the reach the reader has now. Dates given take the place of the kept ones, both together.</summary>
    public static async Task<ToolOutcome> RunKeptAsync(ToolCall call, ReportQuestion question, StudentQuestion asked, ReportFilters sent, int offset, string? note)
    {
        if (sent.Gender is not null)
        {
            return ToolOutcome.Refused("A question about a student takes no gender");
        }

        var (from, to) = (question.From, question.To);
        if (question.Days is { } days)
        {
            var today = DateOnly.FromDateTime(call.Context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
            (from, to) = (ReportRunner.Day(today.AddDays(-days)), ReportRunner.Day(today.AddDays(-1)));
        }

        if ((sent.From ?? sent.To) is not null)
        {
            (from, to) = (sent.From, sent.To);
        }

        var (record, instead) = await FindAsync(call, new RecordAsk(null, asked.ClassId, null, asked.Student, from, to));
        return record is null
            ? instead!
            : OutcomeOf(AnswerOf(record, asked.Parts, offset) with { Key = ReportFinder.AskedKeyOf(question.Id), Saved = note }, record.ClassId);
    }

    // One student's record, or what to answer in its place.
    private static async Task<(StudentRecord? Record, ToolOutcome? Instead)> FindAsync(ToolCall call, RecordAsk ask)
    {
        var result = await call.Context.RequestServices.GetRequiredService<ClassReports>().RecordAsync(call.Caller, ask, call.Ct);
        if (result.Refusal is not null)
        {
            return (null, ToolOutcome.Refused(result.Refusal));
        }

        if (result.Record is not null)
        {
            return (result.Record, null);
        }

        return (null, result.Students.Count == 0 ? ToolOutcome.Refused(ask.Number is null ? NoStudent : NoNumber) : Which(result.Students, classId: null));
    }

    // The parts asked for, in their one order; all when not given.
    private static IReadOnlyList<string> PartsOf(ToolArguments arguments)
    {
        var sent = arguments.Value("parts");
        if (sent.ValueKind == JsonValueKind.Undefined)
        {
            return StudentQuestion.AllParts;
        }

        var asked = sent.ValueKind == JsonValueKind.Array ? sent.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.String ? p.GetString()! : string.Empty).ToList() : [];
        if (asked.Count == 0 || asked.Exists(p => !StudentQuestion.AllParts.Contains(p)))
        {
            arguments.Refuse(BadParts);
        }

        return [.. StudentQuestion.AllParts.Where(asked.Contains)];
    }

    // The number it is kept under; null for an account that was deleted meanwhile.
    private static Task<int?> KeepAsync(ToolCall call, StudentQuestion question, string? from, string? to)
    {
        var services = call.Context.RequestServices;
        return MadeReports.KeepQuestionAsync(
            services.GetRequiredService<NpgsqlDataSource>(), call.Caller.UserId, call.Context.GetConnectedApp(), question.ToJson(), null, from, to,
            services.GetRequiredService<TimeProvider>().GetUtcNow(), call.Ct);
    }

    private static RecordAnswer AnswerOf(StudentRecord record, IReadOnlyList<string> parts, int offset)
    {
        var (attendance, mcqs, recitation) = (record.Attendance, record.Mcqs, record.Recitation);
        var attendancePart = !parts.Contains(StudentQuestion.Attendance) ? null : new AttendancePart(
            attendance.Sessions, attendance.Present, attendance.Percentage, attendance.Sessions == 0 ? NoneRecorded : null,
            [.. attendance.Days.Skip(offset).Take(MostRows).Select(d => new ToolDate(d.Date, d.Present))]);
        var mcqPart = mcqs is null || !parts.Contains(StudentQuestion.Mcqs) ? null : new McqPart(
            mcqs.Published, mcqs.Answered, mcqs.AnsweredPercentage, mcqs.Correct, mcqs.Questions, mcqs.Score, mcqs.Published == 0 ? NoMcqPublished : null,
            [.. mcqs.Rows.Skip(offset).Take(MostRows).Select(q => new ToolRecordMcq(q.Name, q.Topic, q.PublishedOn, q.Answered, q.Correct, q.Questions))]);
        var recitationPart = recitation is null || !parts.Contains(StudentQuestion.Recitation) ? null : RecitationOf(recitation, offset);
        int[] lengths =
        [
            attendancePart is null ? 0 : attendance.Days.Count, mcqPart is null ? 0 : mcqs!.Rows.Count, recitationPart is null ? 0 : recitation!.Days?.Count ?? 0,
        ];
        return new RecordAnswer(
            new StudentPeriod(record.From, record.To), RecordCounts, new RecordStudent(record.Name, record.Number, record.Class, record.Level),
            attendancePart, mcqPart, recitationPart, mcqs is null && parts.Any(p => p != StudentQuestion.Attendance) ? NoMarks : null, (long)offset + MostRows < lengths.Max() ? offset + MostRows : null);
    }

    private static RecitationPart RecitationOf(RecordRecitation recitation, int offset)
    {
        if (recitation.Total == 0)
        {
            return new RecitationPart(0, NoRecitation, null);
        }

        return recitation.Days is null
            ? new RecitationPart(recitation.Total, RecitationLeftOut, null)
            : new RecitationPart(recitation.Total, null, [.. recitation.Days.Skip(offset).Take(MostRows).Select(d => new ToolRecited(d.Date, d.Class, d.Recitation))]);
    }

    // The run log gets the class, never the student.
    private static ToolOutcome OutcomeOf(RecordAnswer answer, int classId) =>
        new(JsonSerializer.Serialize(answer, ReportingJson.Answers.RecordAnswer), false, Searched: true, Rows: 1, ClassId: classId, Named: true);

    // A control character is no part of a name or a class code, and the database takes no NUL.
    private static string? Unfit(string? code, string? name, int? number)
    {
        if (code is null && name is null && number is null)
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

    // Names, member numbers and class codes only, so that the person can say which; no figures.
    private static ToolOutcome Which(IReadOnlyList<AttendedStudent> students, int? classId)
    {
        var named = students.Take(MostNames).Select(s => new ToolMatch(s.Name, s.Number, s.Class)).ToList();
        var answer = new WhichAnswer("Which one?", named, students.Count - named.Count);
        return new ToolOutcome(JsonSerializer.Serialize(answer, ReportingJson.Answers.WhichAnswer), false, Searched: true, Rows: named.Count, ClassId: classId, Named: true);
    }

    private static ToolStudent Of(AttendedStudent student) => new(
        student.Name, student.Class, student.Sessions, student.Present, student.Sessions - student.Present, student.Percentage, student.Sessions == 0 ? NoneRecorded : null);
}
