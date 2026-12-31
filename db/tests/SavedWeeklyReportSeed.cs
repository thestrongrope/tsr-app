using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace Tsr.Db.Tests;

/// <summary>
/// The invented world of the weekly check's saved reports (issue 458). Every session is placed relative to the last completed week of the clock the test runs on (<c>week 0</c>, whose Sunday is <c>S</c>;
/// <c>week k</c> is k weeks before it), so the same findings show on any day. A form is filled on its class's day unless a test says otherwise.
/// Classes (level order SALMAN, ABUZAR, MIQDAD, BILAL), gents unless noted:
/// 98601 MIQDAD Solo, met everything; 98602 ABUZAR Solo, no form in week 0; 98603 SALMAN Else, not held weeks 0 to 2; 98604 MIQDAD Else, not held weeks 0 and 1;
/// 98605 MIQDAD Solo, held but Arabic not taught in weeks 0 to 2 and Aqaed not in weeks 0 and 1; 98606 BILAL Solo, 1 of 3 present, one late form (4 days; another of 3 days);
/// 98607 MIQDAD Else, no teacher; 98608 ladies MIQDAD Lady, not held weeks 0 to 3; 98609 closed; 98610 the demo class AYD1; 98611 SALMAN Solo, 3 of 6 present over two sessions, two late forms (4 and 5 days).
/// </summary>
internal static class SavedWeeklyWorld
{
    public const int Super = 929101;
    public const int GentsAdmin = 929102;
    public const int LadiesAdmin = 929103;
    public const int Coordinator = 929104;
    public const int BothCoordinator = 929105;
    public const int Narrow = 929106;
    public const int Plain = 929107;
    public const int TeacherAlif = 929111;
    public const int TeacherBa = 929112;
    public const int TeacherLady = 929113;

    private const int Weeks = 9;

    private static readonly string[] Subjects = ["arabic", "aqaed", "ahkam", "akhlaq"];

    public static readonly int[] Readers = [Super, GentsAdmin, LadiesAdmin, Coordinator, BothCoordinator, Narrow];

    public sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    public static MembershipTestKit Kit(TimeProvider clock, Action<IServiceCollection>? more = null) =>
        new(services =>
        {
            services.AddSingleton(clock);
            more?.Invoke(services);
        });

    public static DateTimeOffset At(string day) => DateTimeOffset.Parse(day + "T10:00:00Z", CultureInfo.InvariantCulture);

    /// <summary>The Sunday of the last completed week of <paramref name="today"/>.</summary>
    public static DateOnly Sunday(string today)
    {
        var day = DateOnly.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-7);
        return day.AddDays(-(int)day.DayOfWeek);
    }

    public static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static async Task SeedAsync(string today)
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.report_runs restart identity; truncate platform.report_history restart identity; truncate platform.outbox, assessment.spot_quiz_responses, assessment.spot_quiz_questions, assessment.spot_quizzes, assessment.standard_mcqs, "
            + "classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade");
        await SeedReadersAsync();
        await SeedClassesAsync();
        await SeedSessionsAsync(Sunday(today));
        await SeedMcqsAsync();
    }

    private static async Task SeedReadersAsync()
    {
        var ids = new Dictionary<int, int>();
        foreach (var (token, name, gender) in new (int, string, string)[]
        {
            (Super, "Wk Super", "1"), (GentsAdmin, "Wk Gents Admin", "1"), (LadiesAdmin, "Wk Ladies Admin", "2"), (Coordinator, "Wk Coordinator", "1"), (BothCoordinator, "Wk Both", "1"),
            (Narrow, "Wk Narrow", "1"), (Plain, "Wk Plain", "1"), (TeacherAlif, "Wk Teacher Alif", "1"), (TeacherBa, "Wk Teacher Ba", "1"), (TeacherLady, "Wk Teacher Lady", "2"),
        })
        {
            ids[token] = await MembershipTestKit.AddMemberAsync(token, name, gender);
        }

        await TestDatabase.ExecuteAsync(
            $"update membership.member_profiles set mobile = '9800000001', country = 'India' where user_id in ({ids[TeacherAlif]}, {ids[TeacherBa]}, {ids[TeacherLady]}); "
            + $"insert into access.user_roles (user_id, roleid) values ({ids[Super]}, 1), ({ids[GentsAdmin]}, 3), ({ids[LadiesAdmin]}, 4), ({ids[Coordinator]}, 5), ({ids[BothCoordinator]}, 5), ({ids[Narrow]}, 5); "
            + $"insert into access.user_permissions (user_id, permission) values ({ids[Narrow]}, 'reports:read:all'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'solo'), (2, {BothCoordinator}, 1, 'solo'), (3, {BothCoordinator}, 2, 'lady'), (4, {Narrow}, 1, 'solo'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (1, 'city', false, 'Solo'), (2, 'city', false, 'Solo'), (3, 'city', false, 'Lady'), (4, 'city', false, 'Solo'); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (2, 'AG', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3), (4, 'BL', 'BILAL', 4) "
            + "on conflict (id) do update set name = excluded.name, sort_order = excluded.sort_order");
    }

    private static async Task SeedClassesAsync()
    {
        var rows = new (int Id, string Code, int Level, int? Teacher, int Gender, string City, string Status)[]
        {
            (98601, "WK-1", 3, TeacherAlif, 1, "Solo", "A"), (98602, "WK-2", 2, TeacherBa, 1, "Solo", "A"), (98603, "WK-3", 1, TeacherAlif, 1, "Else", "A"), (98604, "WK-4", 3, TeacherBa, 1, "Else", "A"),
            (98605, "WK-5", 3, TeacherAlif, 1, "Solo", "A"), (98606, "WK-6", 4, TeacherAlif, 1, "Solo", "A"), (98607, "WK-7", 3, null, 1, "Else", "A"), (98608, "WK-L-8", 3, TeacherLady, 2, "Lady", "A"),
            (98609, "WK-9", 3, TeacherAlif, 1, "Solo", "I"), (98610, "AYD1", 3, TeacherAlif, 1, "Solo", "A"), (98611, "WK-11", 1, TeacherBa, 1, "Solo", "A"),
        };
        var values = string.Join(", ", rows.Select(c =>
            $"({c.Id}, '{c.Code}', 1, 'wk{c.Id}', 'Class', {c.Level}, {c.Teacher?.ToString(CultureInfo.InvariantCulture) ?? "null"}, {c.Gender}, 'Offline', '{c.Status}', '{c.City}', 'India', 'Wk Hall', {Super}, date '2019-01-07')"));
        await TestDatabase.ExecuteAsync("insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, city, country, location, created_by, started_on) values " + values);

        // Mondays, so that the pending report has dates to miss.
        await TestDatabase.ExecuteAsync(
            $"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) select c, 1, 18, 0, 'Asia/Kolkata', {Super} from unnest(array[98601, 98602, 98604, 98608, 98611]) c");
    }

    /// <summary>One session: the class, the weeks back, the day of that week (1 Monday), whether held, the subjects not taught, and the days after which the form was filled.</summary>
    public static Task SessionAsync(DateOnly sunday, int classId, int week, int day = 1, bool held = true, string without = "", int filledAfter = 0)
    {
        var on = Iso(sunday.AddDays((-7 * week) + day));
        var taught = string.Join(", ", Subjects.Select(s => held && !without.Contains(s, StringComparison.Ordinal) ? "'Y'" : "'N'"));
        return TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, non_conduction_reason, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, created_by, created_at) values "
            + $"({classId}, {TeacherAlif}, date '{on}', {(held ? 1 : 0)}, {(held ? "null" : "'Holiday'")}, {taught}, {Super}, (date '{on}' + {filledAfter}) + time '12:00' at time zone 'UTC')");
    }

    /// <summary>Attendance of the class's session of that week and day: <paramref name="present"/> of <paramref name="marked"/>.</summary>
    public static Task MarkAsync(DateOnly sunday, int classId, int week, int day, int present, int marked) =>
        TestDatabase.ExecuteAsync(
            "insert into classes.class_attendance (session_id, token, present) select s.id, 900000 + g, (g <= " + present.ToString(CultureInfo.InvariantCulture) + ")::int "
            + $"from classes.class_sessions s, generate_series(1, {marked}) g where s.class_id = {classId} and s.conducted_on = date '{Iso(sunday.AddDays((-7 * week) + day))}'");

    private static async Task SeedSessionsAsync(DateOnly sunday)
    {
        for (var week = 0; week < Weeks; week++)
        {
            await SessionAsync(sunday, 98601, week);
            if (week > 0)
            {
                await SessionAsync(sunday, 98602, week);
            }

            await SessionAsync(sunday, 98603, week, held: week > 2);
            await SessionAsync(sunday, 98604, week, held: week > 1);
            await SessionAsync(sunday, 98605, week, without: week < 2 ? "arabic aqaed" : week == 2 ? "arabic" : "");
            await SessionAsync(sunday, 98606, week, filledAfter: week == 1 ? 3 : week == 2 ? 4 : 0);
            await SessionAsync(sunday, 98607, week);
            await SessionAsync(sunday, 98608, week, held: week > 3);
            await SessionAsync(sunday, 98609, week, filledAfter: 6);
            await SessionAsync(sunday, 98610, week, filledAfter: 6);
            await SessionAsync(sunday, 98611, week, filledAfter: week == 1 ? 4 : week == 2 ? 5 : 0);
        }

        await SessionAsync(sunday, 98611, 0, day: 3);
        await MarkAsync(sunday, 98601, 0, 1, 3, 3);
        await MarkAsync(sunday, 98606, 0, 1, 1, 3);
        await MarkAsync(sunday, 98611, 0, 1, 1, 4);
        await MarkAsync(sunday, 98611, 0, 3, 2, 2);
    }

    private static async Task SeedMcqsAsync()
    {
        await TestDatabase.ExecuteAsync(
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order, created_by) values "
            + $"('WKM1', 1, 3, 'Tp', 'S', 'L', 'Miqdad one', 1, {Super}), ('WKM2', 1, 3, 'Tp', 'S', 'L', 'Miqdad two', 2, {Super}), ('WKA1', 1, 2, 'Tp', 'S', 'L', 'Abuzar one', 1, {Super})");
        var copies = new (int Class, string Code, bool Published)[] { (98601, "WKM1", true), (98601, "WKM2", false), (98604, "WKM1", false), (98608, "WKM1", false) };
        var values = string.Join(", ", copies.Select((c, i) =>
            $"({998701 + i}, 'WKQ{i}', '{c.Code}', 1, 3, 'q', {c.Class}, 1, 'Tp', {(c.Published ? "timestamptz '2019-03-10 10:11:12+00'" : "null")}, {(c.Published ? "929111" : "null")}, 929111)"));
        await TestDatabase.ExecuteAsync("insert into assessment.spot_quizzes (id, code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, topic, published_at, published_by, created_by) values " + values);
    }
}
