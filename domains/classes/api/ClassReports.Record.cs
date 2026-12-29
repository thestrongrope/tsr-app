using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// Whose record is asked: part of a name or a member number, with a class code or without; and the period as sent. A <paramref name="ClassId"/> is of a kept question run again.
/// </summary>
public sealed record RecordAsk(string? ClassCode, int? ClassId, string? Name, int? Number, string? From, string? To);

/// <summary><paramref name="Percentage"/> is null when no attendance is recorded.</summary>
public sealed record RecordAttendance(int Sessions, int Present, int? Percentage, IReadOnlyList<AttendedDay> Days);

/// <summary>One standard MCQ of the class published in the period; never a question, an option or the answer chosen.</summary>
public sealed record RecordMcq(string Name, string Topic, string PublishedOn, bool Answered, int Correct, int Questions);

/// <summary>A percentage is null when there is nothing to divide by.</summary>
public sealed record RecordMcqs(int Published, int Answered, int? AnsweredPercentage, int Correct, int Questions, int? Score, IReadOnlyList<RecordMcq> Rows);

public sealed record RecordRecited(string Date, string Class, int Recitation);

/// <summary><paramref name="Days"/> is null when the total is 0, or some of it was given in a class the reader may not open.</summary>
public sealed record RecordRecitation(int Total, IReadOnlyList<RecordRecited>? Days);

/// <summary>One student's figures in one class, as the student performance report's page of that student shows them: without an attendance mark in the period it shows nothing, so <paramref name="Mcqs"/> and <paramref name="Recitation"/> are null.</summary>
public sealed record StudentRecord(
    string From, string To, string Name, int Number, string Class, int ClassId, string Level, RecordAttendance Attendance, RecordMcqs? Mcqs, RecordRecitation? Recitation);

/// <summary>A record; or, when the ask is not of one student in one class, those it matches (none: there is no such student to the caller); or why it is refused.</summary>
public sealed record RecordResult(StudentRecord? Record, IReadOnlyList<AttendedStudent> Students, string? Refusal);

// A student's record for a member's connected AI app (REP-R132 to R139): the student is found as for the attendance, and the figures are those of the student report's page (domain/StudentsReport.cs).
public sealed partial class ClassReports
{
    public async Task<RecordResult> RecordAsync(Caller caller, RecordAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var search = await SearchAsync(caller, new AttendanceAsk(ask.ClassCode, ask.Name, ask.Number, ask.From, ask.To), ask.ClassId, ct);
        if (search.Refusal is not null || search.Found.Count != 1)
        {
            return new RecordResult(null, [.. search.Found.Select(c => c.Student)], search.Refusal);
        }

        var (one, range) = (search.Found[0], search.Range!);
        var (token, classId) = ((int)one.Token, one.Student.ClassId);

        // Null when the student left the class between the two reads.
        if (await StudentsReport.MemberAsync(_db, classId, token, ct) is not { } member)
        {
            return new RecordResult(null, [], null);
        }

        var gender = search.Reach.First(r => r.Ids.Contains(classId)).Gender;
        var marks = await StudentsReport.MarksAsync(_db, classId, token, range, ct);
        if (marks.Count == 0)
        {
            return new RecordResult(
                new StudentRecord(range.From, range.To, member.Name, token, member.Class, classId, member.Level, new RecordAttendance(0, 0, null, []), null, null), [], null);
        }

        var reach = await _permissions.ReachAsync(caller, "reports:read", ct);
        var rows = await StudentsReport.RowsAsync(_db, new StudentsReport.RowsAsk(reach, gender, range, token, classId, member, marks), ct);
        return rows is null ? new RecordResult(null, [], StudentRows.TooMany) : new RecordResult(RecordOf(rows, token), [], null);
    }

    /// <summary>The codes of those of <paramref name="classIds"/> that are in the caller's reach now.</summary>
    public async Task<IReadOnlyDictionary<int, string>> ClassCodesAsync(Caller caller, IReadOnlyCollection<int> classIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(classIds);
        int[] ids = [.. (await ReachedAsync(_db, _permissions, caller, ct)).Intersect(classIds)];
        var codes = await _db.ListAsync(
            $"""
            select id as "Id", code::text as "Code" from classes.classes where id = any({ids}) limit {MaxClasses}
            """,
            r => new Coded(r.Int("Id"), r.Text("Code")),
            ct);
        return codes.ToDictionary(c => c.Id, c => c.Code);
    }

    private static StudentRecord RecordOf(StudentsReport.Rows rows, int token)
    {
        var (answer, sums) = (rows.Answer, rows.Answer.Summary);
        var attendance = new RecordAttendance(
            sums.Sessions, sums.Present, sums.Attendance, [.. answer.Sessions.Select(s => new AttendedDay(s.Date, s.Present))]);
        var mcqs = new RecordMcqs(
            sums.Mcqs, sums.McqsAnswered, sums.Mcqs == 0 ? null : sums.McqAttempted, sums.Correct, sums.Questions, sums.Questions == 0 ? null : sums.McqScore,
            [.. answer.Mcqs.Select(q => new RecordMcq(q.Name, q.Topic, q.PublishedOn, q.Answered, q.Correct, q.Questions))]);
        var recitation = new RecordRecitation(rows.Recitation, answer.Recited is null ? null : [.. answer.Recited.Select(r => new RecordRecited(r.Date, r.Class, r.Recitation))]);
        return new StudentRecord(answer.From, answer.To, answer.Name, token, answer.Class, answer.ClassId, answer.Level, attendance, mcqs, recitation);
    }
}
