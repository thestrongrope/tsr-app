using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The coordinator's review of the last completed week, as data: what GET /reports/this-week and the saved reports of the weekly check both read, so the two cannot differ (PHP thisweek.php report,
/// mis.php weeklyReport, weekAttendance, subjectsTaughtOnDays, lastCompletedWeek). The rules are <see cref="ThisWeekRules"/>. The caller has already narrowed the class ids to what the reader may see.
/// Copied: the review window is the last completed week (the week of today minus seven days) and the eight weeks before it; a class's start is its own started_on, else its creation day;
/// the attendance average and percent round half away from zero.
/// Deviations: at most 100000 session rows, subject rows and attended sessions (PHP has no bound); the week is always whole, Sunday to Saturday (PHP cut it at New Year, and then took the lists from another week than the one shown).
/// </summary>
internal static class WeekReview
{
    private const int Weeks = 9;
    private const int MaxRows = 100000;

    internal sealed record ClassRow(int Id, string Code, string Level, string? Teacher, int? TeacherToken, DateOnly StartedOn);

    /// <summary>A held session of the week that has attendance marks.</summary>
    internal sealed record AttendedSession(int ClassId, DateOnly On, long Present, long Marked);

    /// <summary>
    /// <see cref="Weeks"/> are the last nine weeks, the reviewed one last; <see cref="Cells"/> and <see cref="Subjects"/> hold a value per week, by class id. <see cref="Complete"/> is false when a read stopped at its row cap.
    /// </summary>
    internal sealed record Loaded(
        DateOnly From, DateOnly To, IReadOnlyList<ThisWeekRules.WeekRef> Weeks, IReadOnlyList<ClassRow> Classes, IReadOnlyDictionary<int, IReadOnlyList<string>> Cells,
        IReadOnlyDictionary<int, Dictionary<string, bool[]>> Subjects, IReadOnlyList<AttendedSession> Attendance, bool Complete);

    private sealed record TaughtRow(int ClassId, DateOnly ConductedOn, bool Arabic, bool Aqaed, bool Ahkam, bool Akhlaq);

    /// <summary>Queries: the classes, the sessions of the nine weeks (one per class and day), the subjects taught, the attendance of the week.</summary>
    public static async Task<Loaded> LoadAsync(NpgsqlDataSource db, int[] ids, DateOnly today, CancellationToken ct)
    {
        var last = ReportCalendar.LastWhole(today);
        var (start, end) = ReportCalendar.Window(ReportMonthOf(last.Min.AddDays(-7 * (Weeks - 1))), ReportMonthOf(last.Max), today);
        var months = WeeklyGrid.Months(start, end);
        var weeks = ThisWeekRules.RecentWeeks(months, last.Max, Weeks);

        var classes = await ClassesAsync(db, ids, ct);
        var conducted = await WeeklySessions.ByClassAndDayAsync(db, ids, start, end, ct);
        var taught = weeks.Count == 0 ? [] : await TaughtAsync(db, ids, weeks[0].Start, last.Max, ct);
        var attendance = await AttendanceAsync(db, ids, last.Min, last.Max, ct);

        var allWeeks = months.SelectMany(m => m.Weeks).ToList();
        // DistinctBy: a teacher's number held by two accounts gives the class twice, and This Week lists it twice, as PHP.
        var cells = classes.DistinctBy(c => c.Id).ToDictionary(
            c => c.Id,
            c =>
            {
                var days = conducted.ByClass.GetValueOrDefault(c.Id) ?? [];
                return (IReadOnlyList<string>)[.. weeks.Select(w => WeeklyGrid.CellOf(days, allWeeks[w.Position]))];
            });
        var complete = conducted.Complete && taught.Count < MaxRows && attendance.Count < MaxRows;
        return new Loaded(last.Min, last.Max, weeks, classes, cells, ThisWeekRules.TaughtFlags(taught, weeks), attendance, complete);
    }

    /// <summary>The summary and the lists. <paramref name="mobiles"/> are the numbers the reader may see, by teacher token; a caller that shows none passes none.</summary>
    public static ThisWeekRules.Screen Assemble(Loaded review, IReadOnlyDictionary<int, string> mobiles)
    {
        ArgumentNullException.ThrowIfNull(review);
        var inputs = review.Classes.Select(c => ToInput(review, c, mobiles)).ToList();
        var fractions = review.Attendance.GroupBy(a => a.ClassId).ToDictionary(g => g.Key, g => (double)g.Sum(a => a.Present) / g.Sum(a => a.Marked));
        return ThisWeekRules.Assemble([.. review.Weeks.Select(w => w.Start)], inputs, fractions);
    }

    private static string ReportMonthOf(DateOnly day) => day.ToString("MM-yyyy", System.Globalization.CultureInfo.InvariantCulture);

    private static ThisWeekRules.ClassInput ToInput(Loaded review, ClassRow c, IReadOnlyDictionary<int, string> mobiles)
    {
        var mobile = c.TeacherToken is { } token ? mobiles.GetValueOrDefault(token) : null;
        return new ThisWeekRules.ClassInput(
            c.Id, c.Code, c.Level, PhpCast.StrOrNull(c.Teacher), c.TeacherToken, PhpCast.StrOrNull(mobile), c.StartedOn, review.Cells[c.Id],
            review.Subjects.TryGetValue(c.Id, out var subjects) ? subjects : new Dictionary<string, bool[]>());
    }

    // PHP getAll: the level must exist (inner join), the teacher's name may be missing; order gender, level order, id.
    private static async Task<List<ClassRow>> ClassesAsync(NpgsqlDataSource db, int[] ids, CancellationToken ct) =>
        await db.ListAsync(
            $"""
                select c.id as "Id", c.code::text as "Code", cl.name::text as "Level", u.name::text as "Teacher", c.teacher as "TeacherToken",
                       coalesce(c.started_on, (c.created_at at time zone 'UTC')::date) as "StartedOn"
                from classes.classes c
                join classes.class_levels cl on cl.id = c.class_level_id
                left join membership.v_members u on u.token = c.teacher
                where c.id = any({ids})
                order by c.gender, cl.sort_order, c.id
                """,
            r => new ClassRow(r.Int("Id"), r.Text("Code"), r.Text("Level"), r.TextOrNull("Teacher"), r.IntOrNull("TeacherToken"), r.Date("StartedOn")),
            ct);

    // PHP subjectsTaughtOnDays: the held sessions of the window with the subjects taught (flag '1' or 'Y').
    private static async Task<List<(int ClassId, DateOnly On, IReadOnlySet<string> Subjects)>> TaughtAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var rows = await db.ListAsync(
            $"""
                select s.class_id as "ClassId", s.conducted_on as "ConductedOn", s.arabic_conducted in ('1', 'Y') as "Arabic", s.aqaed_conducted in ('1', 'Y') as "Aqaed",
                       s.ahkam_conducted in ('1', 'Y') as "Ahkam", s.akhlaq_conducted in ('1', 'Y') as "Akhlaq"
                from classes.class_sessions s
                where s.conducted_on >= {from} and s.conducted_on <= {to} and s.conducted = 1 and s.class_id = any({ids})
                limit {MaxRows}
                """,
            r => new TaughtRow(r.Int("ClassId"), r.Date("ConductedOn"), r.Bool("Arabic"), r.Bool("Aqaed"), r.Bool("Ahkam"), r.Bool("Akhlaq")),
            ct);
        return [.. rows.Select(r => (r.ClassId, r.ConductedOn, (IReadOnlySet<string>)Taught(r)))];
    }

    private static HashSet<string> Taught(TaughtRow row)
    {
        var taught = new HashSet<string>();
        foreach (var (subject, flag) in new[] { ("arabic", row.Arabic), ("aqaed", row.Aqaed), ("ahkam", row.Ahkam), ("akhlaq", row.Akhlaq) })
        {
            if (flag)
            {
                taught.Add(subject);
            }
        }

        return taught;
    }

    // PHP weekAttendance: present over marked of the sessions held in the week (added up per class in Assemble); a session with nothing marked is left out.
    private static async Task<List<AttendedSession>> AttendanceAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.ListAsync(
            $"""
                select s.class_id as "ClassId", s.conducted_on as "On", coalesce(sum(a.present), 0)::bigint as "Present", count(a.session_id) as "Marked"
                from classes.class_attendance a
                join classes.class_sessions s on s.id = a.session_id
                where s.conducted = 1 and s.conducted_on >= {from} and s.conducted_on <= {to} and s.class_id = any({ids})
                group by s.id, s.class_id, s.conducted_on
                order by s.conducted_on, s.id
                limit {MaxRows}
                """,
            r => new AttendedSession(r.Int("ClassId"), r.Date("On"), r.Long("Present"), r.Long("Marked")),
            ct);
}
