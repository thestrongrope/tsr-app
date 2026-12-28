using System.Globalization;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// Class sessions, Subjects taught and Active teachers for the saved reports (issue 504): the queries and rules of the reports they replace (<see cref="SessionOverview"/>, <see cref="SubjectConductionReport"/>, <see cref="ActiveTeachers"/>),
/// whose texts go under the column's key. A class is given once also when two accounts hold its teacher's number.
/// </summary>
internal static class ClassLists
{
    private sealed record CountRow(int ClassId, int Sessions);

    private sealed record Taught(string Key, string Topic);

    /// <summary>Every class with all its sessions, those of the period (held or not) and the last one.</summary>
    public static async Task<ClassFigures.Found> SessionsAsync(NpgsqlDataSource db, int[] ids, IReadOnlyList<ReportClass> inScope, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await SessionOverview.RowsAsync(db, ids, ct);
        var inPeriod = (await db.ListAsync(
            $"""
            select s.class_id as "ClassId", count(1)::int as "Sessions" from classes.class_sessions s
            where s.class_id = any({ids}) and s.conducted_on >= {from} and s.conducted_on <= {to}
            group by s.class_id
            """,
            r => new CountRow(r.Int("ClassId"), r.Int("Sessions")),
            ct)).ToDictionary(r => r.ClassId, r => r.Sessions);
        var known = inScope.Select(c => c.Id).ToHashSet();
        var listed = rows.DistinctBy(r => r.Id).Where(r => known.Contains(r.Id)).Select(r => new ListedClass(
            r.Id,
            null,
            new Dictionary<string, int> { ["sessions"] = r.Total, ["period"] = inPeriod.GetValueOrDefault(r.Id) },
            new Dictionary<string, string?>
            {
                ["lastOn"] = r.LastOn is { } on ? Iso(on) : null, ["quran"] = OrNull(r.Quran),
                ["arabic"] = OrNull(r.Arabic), ["aqaed"] = OrNull(r.Aqaed), ["ahkam"] = OrNull(r.Ahkam), ["akhlaq"] = OrNull(r.Akhlaq), ["other"] = OrNull(r.Other),
            }));
        return new ClassFigures.Found([.. listed], [], Complete: true);
    }

    /// <summary>The sessions of the period of one class, newest first.</summary>
    public static async Task<IReadOnlyList<ReportItem>> SessionItemsAsync(
        NpgsqlDataSource db, Permissions permissions, Caller caller, int classId, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        var period = await ClassSessionHistory.LoadPeriodAsync(db, permissions, caller, classId, from, to, today, ct);
        return [.. period.Sessions.Select(s => new ReportItem(
            classId, s.Held ? "held" : "notHeld", DateOnly.ParseExact(s.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture), null, null, SubjectsOf(s),
            s.Held ? s.Present : null, s.Held ? s.Marked : null, null, s.Reason, s.Duration, Quran: QuranOf(s)))];
    }

    /// <summary>
    /// A row for each class and week, Monday to Sunday, in which it was held in the period: the last day it met and the topics of each subject. The old report names the week by its number in the year, so there the week across New Year is two.
    /// </summary>
    public static async Task<ClassFigures.Found> SubjectsAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var sessions = await SubjectConductionReport.SessionsAsync(db, ids, from, to, ct);
        var weeks = sessions.GroupBy(s => (s.ClassId, Monday: s.ConductedOn.AddDays(-(((int)s.ConductedOn.DayOfWeek + 6) % 7))));
        return new ClassFigures.Found([.. weeks.Select(w => new ListedClass(w.Key.ClassId, null, null, WordsOf(w.Key.Monday, [.. w])))], [], sessions.Count < SubjectConductionReport.MaxSessions);
    }

    /// <summary>A row for each teacher whose own gender is the one asked for, under the first class taught; the classes attended are those of the reader's reach.</summary>
    public static async Task<ClassFigures.Found> TeachersAsync(NpgsqlDataSource db, int[] ids, int gender, CancellationToken ct)
    {
        var (classes, attends) = await ActiveTeachers.RowsAsync(db, ids, gender, ct);
        var taught = classes.DistinctBy(c => c.ClassId).ToList();
        var idsOf = taught.OrderBy(c => c.SortOrder).ThenBy(c => c.ClassId).ToLookup(c => c.Teacher, c => c.ClassId);
        var listed = ActiveTeachers.Build(taught, [.. attends.DistinctBy(a => (a.Token, a.ClassId))]).Select(t => new ListedClass(
            idsOf[t.Token].First(),
            null,
            new Dictionary<string, int> { ["classes"] = t.TotalClasses },
            new Dictionary<string, string?>
            {
                ["teacher"] = OrNull(t.Name), ["level"] = t.MaxLevel, ["teaches"] = t.ConductingClasses, ["attends"] = t.AttendingClass, ["taughtBy"] = OrNull(t.SelfTeacher),
            },
            [.. idsOf[t.Token]]));
        return new ClassFigures.Found([.. listed], [], attends.Count < ActiveTeachers.MaxAttended);
    }

    private static Dictionary<string, string?> WordsOf(DateOnly monday, IReadOnlyList<SubjectConductionReport.SessionRow> sessions)
    {
        string? Topics(Func<SubjectConductionReport.SessionRow, string> of) => OrNull(sessions.Select(of).Aggregate(string.Empty, SubjectWeeks.Join));
        return new Dictionary<string, string?>
        {
            ["week"] = monday.ToString("d MMM", CultureInfo.InvariantCulture) + " to " + monday.AddDays(6).ToString("d MMM yyyy", CultureInfo.InvariantCulture),
            ["heldOn"] = Iso(sessions[^1].ConductedOn),
            ["arabic"] = Topics(s => s.Arabic), ["aqaed"] = Topics(s => s.Aqaed), ["ahkam"] = Topics(s => s.Ahkam), ["akhlaq"] = Topics(s => s.Akhlaq), ["other"] = Topics(s => s.Other),
        };
    }

    // Each subject taught or with a topic written, "Arabic: Verbs; Aqaed".
    private static string? SubjectsOf(ClassSessionHistory.Item s)
    {
        Taught[] subjects = [new("arabic", s.Arabic), new("aqaed", s.Aqaed), new("ahkam", s.Ahkam), new("akhlaq", s.Akhlaq), new("other", s.Other)];
        return OrNull(string.Join("; ", subjects.Where(t => t.Topic.Length > 0 || s.Subjects.Contains(t.Key)).Select(t => char.ToUpperInvariant(t.Key[0]) + t.Key[1..] + (t.Topic.Length > 0 ? ": " + t.Topic : string.Empty))));
    }

    // The history writes a verse of 0 as ":0"; the row's last verse does not.
    private static string? QuranOf(ClassSessionHistory.Item s) => OrNull(s.Quran.EndsWith(":0", StringComparison.Ordinal) ? s.Quran[..^2] : s.Quran);

    private static string? OrNull(string? text) => string.IsNullOrEmpty(text) ? null : text;

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
