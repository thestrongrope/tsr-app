using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// Whose attendance is asked: a class by its code, part of a student's name, a member number, or a class with one of the two; and the period as sent (YYYY-MM-DD; none: the student report's). A <paramref name="Number"/> is exact and wins over the name.
/// </summary>
public sealed record AttendanceAsk(string? ClassCode, string? Name, int? Number, string? From, string? To);

/// <summary>One student in one class. <paramref name="Percentage"/> is null when no attendance is recorded in the period.</summary>
public sealed record AttendedStudent(string Name, int Number, string Class, int ClassId, int Sessions, int Present, int? Percentage);

/// <summary>One mark of a held session, newest first.</summary>
public sealed record AttendedDay(string Date, bool Present);

/// <summary>
/// <paramref name="Class"/> and <paramref name="ClassId"/> are those of the class asked for.
/// With a name or a number, <paramref name="Students"/> are those it matches, or the one of exactly that name; <paramref name="Days"/> is given when that is one student.
/// </summary>
public sealed record AttendanceData(string From, string To, string? Class, int? ClassId, IReadOnlyList<AttendedStudent> Students, IReadOnlyList<AttendedDay>? Days);

public sealed record AttendanceResult(AttendanceData? Data, string? Refusal);

// Student attendance for a member's connected AI app (REP-R108 to R115): the reach, period, query and arithmetic of the student report (domain/StudentsReport.cs), with the roster's
// students of no mark kept.
public sealed partial class ClassReports
{
    internal const string NoClass = "Class not found";
    internal const string SharedCode = "More than one class has that code: open the report in TSR";
    private const string TooManyStudents = "There are too many students. Give a class";

    internal sealed record Coded(int Id, string Code);

    private sealed record Candidate(long Token, AttendedStudent Student, bool Matches, bool Exact);

    private sealed record Search(DateRange? Range, Coded? Class, List<Candidate> Found, List<(int Gender, int[] Ids)> Reach, string? Refusal)
    {
        public static Search Refused(string refusal) => new(null, null, [], [], refusal);
    }

    public async Task<AttendanceResult> AttendanceAsync(Caller caller, AttendanceAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var search = await SearchAsync(caller, ask, classId: null, ct);
        if (search.Refusal is not null)
        {
            return new AttendanceResult(null, search.Refusal);
        }

        var (range, coded, found) = (search.Range!, search.Class, search.Found);
        var days = (ask.Number ?? (object?)ask.Name) is not null && found.Count == 1 ? await DaysAsync(found[0], range, ct) : null;
        if (days?.Count > StudentRows.MaxRows)
        {
            return new AttendanceResult(null, StudentRows.TooMany);
        }

        var data = new AttendanceData(range.From, range.To, coded?.Code, coded?.Id, [.. found.Select(c => c.Student)], days);
        return new AttendanceResult(data, null);
    }

    // The period, the class of the code and the students the ask matches, within the caller's reach: what the attendance and the record share. A class id narrows the reach to that class.
    private async Task<Search> SearchAsync(Caller caller, AttendanceAsk ask, int? classId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var (range, invalid) = StudentsReport.PeriodOf(ask.From, ask.To, today);
        if (invalid is not null)
        {
            return Search.Refused(invalid);
        }

        var reach = await ReachedByGenderAsync(_db, _permissions, caller, ct);
        int[] reached = [.. reach.SelectMany(r => r.Ids).Where(id => classId is null || id == classId)];
        var coded = ask.ClassCode is null ? null : await CodedAsync(_db, reached, ask.ClassCode, ct);
        if (coded is { Count: 0 })
        {
            return Search.Refused(NoClass);
        }

        // No rule of the database keeps two classes from one code, and an answer is of one class.
        if (coded is { Count: > 1 })
        {
            return Search.Refused(SharedCode);
        }

        int[] ids = coded is null ? reached : [.. coded.Select(c => c.Id)];
        var name = ask.Number is null ? ask.Name : null;
        var rows = await StudentsReport.RosterAsync(_db, ids, range!, name, ct);
        if (rows.Count >= StudentsReport.MaxStudents)
        {
            return Search.Refused(TooManyStudents);
        }

        var found = Chosen(Candidates([.. rows.Where(r => ask.Number is null || r.Token == ask.Number)], name));
        return new Search(range, coded?[0], found, reach, null);
    }

    // The marks behind one student's figures, as the report's rows of that student; one more than the most, so that a longer list is known.
    private async Task<List<AttendedDay>> DaysAsync(Candidate one, DateRange range, CancellationToken ct) =>
        [.. (await StudentsReport.MarksAsync(_db, one.Student.ClassId, (int)one.Token, range, ct)).Select(m => new AttendedDay(StudentRows.Day(m.Day), m.Present == 1))];

    internal static async Task<int[]> ReachedAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, CancellationToken ct) =>
        [.. (await ReachedByGenderAsync(db, permissions, caller, ct)).SelectMany(r => r.Ids)];

    // The student report's classes, for each gender the caller may ask it for.
    private static async Task<List<(int Gender, int[] Ids)>> ReachedByGenderAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, CancellationToken ct)
    {
        List<(int Gender, int[] Ids)> reached = [];
        foreach (var gender in (int[])[1, 2])
        {
            var (scope, _) = await ReportScope.OpenAsync(gender == 2 ? "2" : null, permissions, caller, ct);
            if (scope?.Gender == gender)
            {
                reached.Add((gender, await scope.ClassIdsAsync(db, 0, ct)));
            }
        }

        return reached;
    }

    /// <summary>The classes of <paramref name="reached"/> that carry the code.</summary>
    internal static Task<List<Coded>> CodedAsync(NpgsqlDataSource db, int[] reached, string code, CancellationToken ct) =>
        db.ListAsync(
            $"""
            select id as "Id", code::text as "Code" from classes.classes where id = any({reached}) and lower(code::text) = lower({code}::text) order by id limit {MaxClasses}
            """,
            r => new Coded(r.Int("Id"), r.Text("Code")),
            ct);

    // One candidate for each student and class: a member number two accounts hold is one student under both names.
    private static List<Candidate> Candidates(List<StudentsReport.StudentRow> rows, string? name) =>
        [.. rows.GroupBy(r => (r.Token, r.ClassId)).Select(g =>
        {
            var first = g.First();
            var figures = StudentRules.Of(new StudentRules.Sums(first.Sessions, first.Present, 0, 0, 0, 0));
            var student = new AttendedStudent(
                StudentRows.NameOf(g.Select(r => r.Name)), (int)first.Token, first.Class, first.ClassId, first.Sessions, (int)first.Present, first.Sessions == 0 ? null : figures.Attendance);
            return new Candidate(first.Token, student, first.Matches, g.Any(r => string.Equals(r.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase)));
        })];

    // The students the name matches; the one of exactly that name when there is just one such. Without a name, all of them.
    private static List<Candidate> Chosen(List<Candidate> candidates)
    {
        var matched = candidates.Where(c => c.Matches)
            .OrderBy(c => c.Student.Class, StringComparer.Ordinal).ThenBy(c => c.Student.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Token)
            .ToList();
        var exact = matched.Where(c => c.Exact).ToList();
        return exact.Count == 1 ? exact : matched;
    }
}
