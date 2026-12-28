using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>Whose attendance is asked: a class by its code, part of a student's name, or both; and the period as sent (YYYY-MM-DD; none: the student report's).</summary>
public sealed record AttendanceAsk(string? ClassCode, string? Name, string? From, string? To);

/// <summary>One student in one class. <paramref name="Percentage"/> is null when no attendance is recorded in the period.</summary>
public sealed record AttendedStudent(string Name, string Class, int ClassId, int Sessions, int Present, int? Percentage);

/// <summary>One mark of a held session, newest first.</summary>
public sealed record AttendedDay(string Date, bool Present);

/// <summary>
/// <paramref name="Class"/> and <paramref name="ClassId"/> are those of the class asked for. <paramref name="LeftOut"/> counts the students under 18 of the classes searched, whatever name was asked.
/// With a name, <paramref name="Students"/> are those it matches, or the one of exactly that name; <paramref name="Days"/> is given when that is one student.
/// </summary>
public sealed record AttendanceData(string From, string To, string? Class, int? ClassId, IReadOnlyList<AttendedStudent> Students, int LeftOut, IReadOnlyList<AttendedDay>? Days);

public sealed record AttendanceResult(AttendanceData? Data, string? Refusal);

// Student attendance for a member's connected AI app (REP-R108 to R115): the reach, period, query and arithmetic of the student report (domain/StudentsReport.cs), with the roster's
// students of no mark kept and those under 18 removed here, so that their names never leave classes.
public sealed partial class ClassReports
{
    // Only a year of birth is known, so whoever turns 18 this year still counts as under 18.
    private const int AdultAge = 18;

    private const string NoClass = "Class not found";
    private const string TooManyStudents = "There are too many students. Give a class";

    private sealed record Coded(int Id, string Code);

    private sealed record Candidate(long Token, AttendedStudent Student, bool Matches, bool Exact);

    public async Task<AttendanceResult> AttendanceAsync(Caller caller, AttendanceAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var (range, invalid) = StudentsReport.PeriodOf(ask.From, ask.To, today);
        if (invalid is not null)
        {
            return new AttendanceResult(null, invalid);
        }

        var reached = await ReachedAsync(caller, ct);
        var coded = ask.ClassCode is null ? null : await CodedAsync(reached, ask.ClassCode, ct);
        if (coded is { Count: 0 })
        {
            return new AttendanceResult(null, NoClass);
        }

        int[] ids = coded is null ? reached : [.. coded.Select(c => c.Id)];
        var rows = await StudentsReport.RosterAsync(_db, ids, range!, ask.Name, ct);
        if (rows.Count >= StudentsReport.MaxStudents)
        {
            return new AttendanceResult(null, TooManyStudents);
        }

        var minors = await MinorsAsync(rows, today.Year - AdultAge, ct);
        var found = Chosen(Candidates([.. rows.Where(r => !minors.Contains(r.Token))], ask.Name));
        var days = ask.Name is not null && found.Count == 1 ? await DaysAsync(found[0], range!, ct) : null;
        if (days?.Count > StudentRows.MaxRows)
        {
            return new AttendanceResult(null, StudentRows.TooMany);
        }

        var data = new AttendanceData(
            range!.From, range.To, coded?[0].Code, coded?[0].Id, [.. found.Select(c => c.Student)], rows.Where(r => minors.Contains(r.Token)).Select(r => r.Token).Distinct().Count(), days);
        return new AttendanceResult(data, null);
    }

    // The marks behind one student's figures, as the report's rows of that student; one more than the most, so that a longer list is known.
    private async Task<List<AttendedDay>> DaysAsync(Candidate one, DateRange range, CancellationToken ct) =>
        [.. (await StudentsReport.MarksAsync(_db, one.Student.ClassId, (int)one.Token, range, ct)).Select(m => new AttendedDay(StudentRows.Day(m.Day), m.Present == 1))];

    // The student report's classes, for each gender the caller may ask it for.
    private async Task<int[]> ReachedAsync(Caller caller, CancellationToken ct)
    {
        List<int> ids = [];
        foreach (var gender in (int[])[1, 2])
        {
            var (scope, _) = await ReportScope.OpenAsync(gender == 2 ? "2" : null, _permissions, caller, ct);
            if (scope?.Gender == gender)
            {
                ids.AddRange(await scope.ClassIdsAsync(_db, 0, ct));
            }
        }

        return [.. ids];
    }

    private Task<List<Coded>> CodedAsync(int[] reached, string code, CancellationToken ct) =>
        _db.ListAsync(
            $"""
            select id as "Id", code::text as "Code" from classes.classes where id = any({reached}) and lower(code::text) = lower({code}::text) order by id limit {MaxClasses}
            """,
            r => new Coded(r.Int("Id"), r.Text("Code")),
            ct);

    private async Task<HashSet<long>> MinorsAsync(List<StudentsReport.StudentRow> rows, int firstYear, CancellationToken ct)
    {
        int[] tokens = [.. rows.Select(r => (int)r.Token).Distinct()];
        var minors = await _db.ListAsync(
            $"""
            select token::bigint as "Token" from membership.v_known_birth_years where token = any({tokens}) and birth_year >= {firstYear} limit {StudentsReport.MaxStudents}
            """,
            r => r.Long("Token"),
            ct);
        return [.. minors];
    }

    // One candidate for each student and class: a member number two accounts hold is one student under both names.
    private static List<Candidate> Candidates(List<StudentsReport.StudentRow> rows, string? name) =>
        [.. rows.GroupBy(r => (r.Token, r.ClassId)).Select(g =>
        {
            var first = g.First();
            var figures = StudentRules.Of(new StudentRules.Sums(first.Sessions, first.Present, 0, 0, 0, 0));
            var student = new AttendedStudent(
                StudentRows.NameOf(g.Select(r => r.Name)), first.Class, first.ClassId, first.Sessions, (int)first.Present, first.Sessions == 0 ? null : figures.Attendance);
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
