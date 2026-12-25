using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using NUnit.Framework;
using Tsr.Classes.Api.Domain;
using static Tsr.Db.Tests.StudentMatrixTests;

namespace Tsr.Db.Tests;

/// <summary>
/// The rows behind the Class summary's figures (issue 416): GET /reports/class-sessions/{class_id}?from&amp;to beside GET /reports/summary. FIG-R1 (same rows as the figure, the not filled dates too), R3 (the days counted), R6 (who may see them).
/// </summary>
public sealed class ClassRowsTests
{
    private const int Super = 929001;
    private const int Coordinator = 929004;
    private const int Coach = 929061;
    private const string Months = "from=11-2025&to=11-2025";
    private const string From = "2025-10-26";
    private const string To = "2025-12-06";

    private static readonly int[] WorldIds = [101, 102, 103, 104, 105];
    private static readonly string[] TwoDaysSubjects = ["arabic,ahkam,other", "arabic,aqaed,ahkam,akhlaq,other"];
    private static readonly string[] SubjectNames = ["arabic", "aqaed", "ahkam", "akhlaq", "other"];

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade; "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1) on conflict (id) do update set name = excluded.name, sort_order = excluded.sort_order");
        var super_ = await MembershipTestKit.AddMemberAsync(Super, "Cr Super", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({super_}, 1)");
        await MembershipTestKit.AddMemberAsync(Coach, "Cr Coach", "1");
    }

    /// <summary>
    /// November 2025 is counted over 26 Oct to 6 Dec, six weeks. Schedule days: 1 Monday, 4 Thursday, 7 Sunday.
    /// 101 began on Wednesday 12 Nov; 102 has two sessions in one week; 103 has more sessions than slots; 104 has closed subject flags, a session not held with flags and marks, durations 0, null and above 0, and a deleted session; 105 has a deleted schedule.
    /// </summary>
    private static async Task WorldAsync()
    {
        await ClassWithSlotsAsync(101, "2025-11-12", 1);
        await RecordAsync(101, "2025-11-03");
        await RecordAsync(101, "2025-11-17", duration: 30);

        await ClassWithSlotsAsync(102, "2025-01-06", 1, 4);
        await RecordAsync(102, "2025-11-03", duration: 40, flags: "11111");
        await RecordAsync(102, "2025-11-04", duration: 50, flags: "YNYNY");
        await RecordAsync(102, "2025-11-27", held: false);
        await RecordAsync(102, "2025-10-25");
        await RecordAsync(102, "2025-12-07");

        await ClassWithSlotsAsync(103, "2025-01-06", 1);
        foreach (var day in new[] { 3, 4, 10, 11, 17, 18, 24, 25 })
        {
            await RecordAsync(103, $"2025-11-{day:00}");
        }

        await ClassWithSlotsAsync(104, "2025-01-06", 1);
        var held = await RecordAsync(104, "2025-11-03", duration: 0, flags: "NNNNN");
        var missed = await RecordAsync(104, "2025-11-10", held: false, duration: 90, flags: "11111");
        await RecordAsync(104, "2025-11-17", duration: 45, flags: "N1NNN");
        var gone = await RecordAsync(104, "2025-11-24");
        await TestDatabase.ExecuteAsync($"update classes.class_sessions set deleted_at = now() where id = {gone}");
        await TestDatabase.ExecuteAsync(
            $"insert into classes.class_attendance (session_id, token, present) values ({held}, 929081, 1), ({held}, 929082, 0), ({held}, 929083, 1), ({missed}, 929081, 1)");

        await ClassWithSlotsAsync(105, "2025-01-06", 1, 4);
        await TestDatabase.ExecuteAsync("update classes.class_schedules set deleted_at = now() where class_id = 105 and day = 4");
        await RecordAsync(105, "2025-11-06");
    }

    [Test]
    public async Task TC_FIG_R1_10_Every_summary_figure_equals_the_rows_of_the_class_history()
    {
        await WorldAsync();

        var summary = await OkAsync(Super, $"/reports/summary?{Months}");
        var from = (string)summary["periodFrom"]!;
        var to = (string)summary["periodTo"]!;
        Assert.That((from, to), Is.EqualTo((From, To)));
        await using var source = NpgsqlDataSource.Create(TestDatabase.OwnerConnection);
        var sums = await SummaryRows.ForDaysAsync(source, WorldIds, Day(from), Day(to), DateOnly.FromDateTime(DateTime.UtcNow), CancellationToken.None);
        var classes = summary["classes"]!.AsArray().Select(c => c!).ToList();
        Assert.That(classes.Select(c => (int)c["classId"]!), Is.EqualTo(WorldIds));

        foreach (var item in classes)
        {
            var id = (int)item["classId"]!;
            var history = await OkAsync(Super, History(id, from, to));
            var sessions = history["sessions"]!.AsArray().Select(s => s!).ToList();
            var held = sessions.Where(s => (bool)s["held"]!).ToList();
            var timed = held.Where(s => (int?)s["duration"] > 0).ToList();
            var row = sums.Single(r => r.Id == id);
            var name = id.ToString(CultureInfo.InvariantCulture);
            Assert.That(((int)item["conducted"]!, (int)item["notConducted"]!), Is.EqualTo((held.Count, sessions.Count - held.Count)), name);
            Assert.That(history["notFilled"]!.AsArray(), Has.Count.EqualTo(Math.Max(0, (int)item["notFilled"]!)), name);
            Assert.That((int)item["notFilled"]!, Is.EqualTo((int)item["expected"]! - sessions.Count), name);
            Assert.That(
                (row.Submitted, row.Conducted, row.Attended, row.Marked, row.DurationCount, row.Duration),
                Is.EqualTo((sessions.Count, held.Count, (long)sessions.Sum(s => (int)s["present"]!), (long)sessions.Sum(s => (int)s["marked"]!), timed.Count, (long)timed.Sum(s => (int)s["duration"]!))),
                name);
            var counted = SubjectNames.Select(subject => sessions.Count(s => s["subjects"]!.AsArray().Any(v => (string)v! == subject))).ToArray();
            Assert.That(new[] { row.Arabic, row.Aqaed, row.Ahkam, row.Akhlaq, row.Other }, Is.EqualTo(counted), name);
            Assert.That(SubjectNames.Select(subject => (int?)item["subjects"]?[subject]!["count"] ?? 0), Is.EqualTo(counted), name);
        }
    }

    [Test]
    public async Task TC_FIG_R1_11_The_not_filled_dates_are_the_slots_no_session_covers()
    {
        await WorldAsync();

        var expected = new (int Class, string[] Days)[]
        {
            (101, ["2025-12-01"]),
            (102, ["2025-10-27", "2025-10-30", "2025-11-10", "2025-11-13", "2025-11-17", "2025-11-20", "2025-11-24", "2025-12-01", "2025-12-04"]),
            (103, []),
            (104, ["2025-10-27", "2025-12-01"]),
            (105, ["2025-10-27", "2025-11-10", "2025-11-17", "2025-11-24", "2025-12-01"]),
        };
        foreach (var (cls, days) in expected)
        {
            var history = await OkAsync(Super, History(cls, From, To));
            Assert.That(history["notFilled"]!.AsArray().Select(d => (string)d!), Is.EqualTo(days), cls.ToString(CultureInfo.InvariantCulture));
            Assert.That(((string?)history["from"], (string?)history["to"]), Is.EqualTo((From, To)));
        }
    }

    [Test]
    public async Task TC_FIG_R9_01_A_class_on_any_day_of_the_week_is_expected_on_that_day_and_counted_as_often()
    {
        await using var source = NpgsqlDataSource.Create(TestDatabase.OwnerConnection);
        var today = new DateOnly(2025, 12, 31);

        // Wednesday 5 November to Tuesday 11 November holds each weekday once and cuts two weeks.
        for (var day = 1; day <= 7; day++)
        {
            await ClassWithSlotsAsync(100 + day, "2025-01-06", day);
            var slots = await SummaryRows.SlotsAsync(source, 100 + day, Day("2025-11-05"), Day("2025-11-11"), today, CancellationToken.None);
            var row = (await SummaryRows.ForDaysAsync(source, [100 + day], Day("2025-11-05"), Day("2025-11-11"), today, CancellationToken.None)).Single();
            Assert.That(slots.Select(d => d.DayOfWeek), Is.EqualTo(new[] { (DayOfWeek)(day % 7) }), day.ToString(CultureInfo.InvariantCulture));
            Assert.That(row.Expected, Is.EqualTo(1), day.ToString(CultureInfo.InvariantCulture));
        }

        // A range of one Monday expects the Monday class only.
        Assert.That(await SummaryRows.ForDaysAsync(source, [101, 102, 107], Day("2025-11-10"), Day("2025-11-10"), today, CancellationToken.None), Has.Count.EqualTo(1));
        Assert.That(await SummaryRows.SlotsAsync(source, 101, Day("2025-11-10"), Day("2025-11-10"), today, CancellationToken.None), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TC_FIG_R1_12_No_slot_is_expected_before_the_school_started()
    {
        await ClassWithSlotsAsync(101, "2021-01-04", 7, 1);

        var summary = await OkAsync(Super, "/reports/summary?from=11-2021&to=11-2021");
        var history = await OkAsync(Super, History(101, (string)summary["periodFrom"]!, (string)summary["periodTo"]!));
        var item = summary["classes"]!.AsArray().Single()!;

        Assert.That((string?)summary["periodFrom"], Is.EqualTo("2021-10-31"));
        Assert.That(history["notFilled"]!.AsArray(), Has.Count.EqualTo((int)item["notFilled"]!));
        Assert.That((string?)history["notFilled"]![0], Is.EqualTo("2021-11-01"), "Sunday 31 October is before the first day");
    }

    [Test]
    public async Task TC_FIG_R1_19_No_slot_is_expected_in_a_week_that_is_not_over_or_ends_after_the_class_did()
    {
        await ClassWithSlotsAsync(101, "2025-01-06", 1);
        await ClassWithSlotsAsync(102, "2025-01-06", 1);
        await ClassWithSlotsAsync(103, "2025-01-06", 1);
        await TestDatabase.ExecuteAsync(
            "update classes.classes set shutdown_on = date '2025-11-19' where id = 101; update classes.classes set completed_on = date '2025-11-22' where id = 102");
        await using var source = NpgsqlDataSource.Create(TestDatabase.OwnerConnection);

        // Today is the Friday of the week from Sunday 30 November.
        var today = new DateOnly(2025, 12, 5);
        var expected = new (int Class, string[] Days)[]
        {
            (101, ["2025-10-27", "2025-11-03", "2025-11-10"]),
            (102, ["2025-10-27", "2025-11-03", "2025-11-10", "2025-11-17"]),
        };
        foreach (var (cls, days) in expected)
        {
            var slots = await SummaryRows.SlotsAsync(source, cls, Day(From), Day(To), today, CancellationToken.None);
            Assert.That(slots.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), Is.EqualTo(days), cls.ToString(CultureInfo.InvariantCulture));
        }

        foreach (var cls in new[] { 101, 102, 103 })
        {
            var slots = await SummaryRows.SlotsAsync(source, cls, Day(From), Day("2025-12-31"), today, CancellationToken.None);
            var row = (await SummaryRows.ForDaysAsync(source, [cls], Day(From), Day("2025-12-31"), today, CancellationToken.None)).Single();
            Assert.That(slots, Has.Count.EqualTo(row.Expected), cls.ToString(CultureInfo.InvariantCulture));
            Assert.That(slots, Has.All.LessThanOrEqualTo(today), cls.ToString(CultureInfo.InvariantCulture));
        }
    }

    [Test]
    public async Task TC_FIG_R1_13_Each_session_says_its_duration_attendance_and_subjects_with_or_without_dates()
    {
        await WorldAsync();

        var all = await OkAsync(Super, "/reports/class-sessions/104");
        var dated = await OkAsync(Super, History(104, "2025-11-01", "2025-11-30"));

        Assert.That((all["from"], all["to"], all["notFilled"]), Is.EqualTo(((JsonNode?)null, (JsonNode?)null, (JsonNode?)null)));
        Assert.That(dated["sessions"]!.ToJsonString(), Is.EqualTo(all["sessions"]!.ToJsonString()));
        Assert.That(
            all["sessions"]!.AsArray().Select(s => ((string)s!["date"]!, (int?)s["duration"], (int)s["present"]!, (int)s["marked"]!, string.Join(',', s["subjects"]!.AsArray().Select(v => (string)v!)))),
            Is.EqualTo(new (string, int?, int, int, string)[]
            {
                ("2025-11-24", null, 0, 0, string.Empty),
                ("2025-11-17", 45, 0, 0, "aqaed"),
                ("2025-11-10", 90, 0, 0, string.Empty),
                ("2025-11-03", 0, 2, 3, string.Empty),
            }));
        var two = await OkAsync(Super, History(102, "2025-11-03", "2025-11-04"));
        Assert.That(
            two["sessions"]!.AsArray().Select(s => string.Join(',', s!["subjects"]!.AsArray().Select(v => (string)v!))),
            Is.EqualTo(TwoDaysSubjects));
    }

    [Test]
    public async Task TC_FIG_R6_10_A_class_out_of_reach_answers_as_a_missing_one_with_dates()
    {
        await WorldAsync();
        await ClassWithSlotsAsync(106, "2025-01-06", 1, city: "Crother");
        await RecordAsync(106, "2025-11-03");
        var id = await MembershipTestKit.AddMemberAsync(Coordinator, "Cr Coordinator", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({id}, 5); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'cr'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (1, 'city', false, 'Mxville')");

        var outside = await OkAsync(Coordinator, History(106, From, To));
        var missing = await OkAsync(Coordinator, History(999999, From, To));
        var inside = await OkAsync(Coordinator, History(101, From, To));

        Assert.That(outside.ToJsonString(), Is.EqualTo(missing.ToJsonString()));
        Assert.That(outside["sessions"]!.AsArray(), Is.Empty);
        Assert.That(outside["notFilled"]!.AsArray(), Is.Empty);
        Assert.That(inside["sessions"]!.AsArray(), Has.Count.EqualTo(2));
    }

    [TestCase("from=2025-11-01")]
    [TestCase("to=2025-11-01")]
    [TestCase("from=&to=")]
    [TestCase("from=2025-11-31&to=2025-12-01")]
    [TestCase("from=11-2025&to=11-2025")]
    [TestCase("from=2025-11-02&to=2025-11-01")]
    public async Task TC_FIG_R6_11_Half_or_bad_dates_are_422(string query)
    {
        await WorldAsync();

        var answer = await kit.SendAsync(Super, HttpMethod.Get, $"/reports/class-sessions/101?{query}");

        Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "from and to must be dates as YYYY-MM-DD, from not after to")));
    }

    [Test]
    public async Task TC_FIG_R1_14_A_period_longer_than_a_year_is_answered()
    {
        await WorldAsync();

        var history = await OkAsync(Super, History(101, "0001-01-01", "9999-12-31"));

        Assert.That(history["sessions"]!.AsArray(), Has.Count.EqualTo(2));
    }

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string History(int classId, string from, string to) => $"/reports/class-sessions/{classId}?from={from}&to={to}";

    private static async Task ClassWithSlotsAsync(int id, string startedOn, int day, int? second = null, string city = "Mxville")
    {
        await ClassAsync(id, "CR-G-" + id.ToString(CultureInfo.InvariantCulture), 1, 1, Coach, city: city);
        await TestDatabase.ExecuteAsync($"update classes.classes set started_on = date '{startedOn}' where id = {id}");
        int[] slots = second is null ? [day] : [day, second.Value];
        foreach (var slot in slots)
        {
            await TestDatabase.ExecuteAsync($"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) values ({id}, {slot}, 18, 0, 'Asia/Kolkata', {Super})");
        }
    }

    /// <summary><paramref name="flags"/> are arabic, aqaed, ahkam, akhlaq and other, one character each.</summary>
    private static Task<int> RecordAsync(int classId, string day, bool held = true, int? duration = null, string flags = "NNNNN") =>
        TestDatabase.ScalarAsync<int>(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by, duration, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, other_conducted) values "
            + $"({classId}, {Coach}, date '{day}', {(held ? 1 : 0)}, {Super}, {duration?.ToString(CultureInfo.InvariantCulture) ?? "null"}, '{flags[0]}', '{flags[1]}', '{flags[2]}', '{flags[3]}', '{flags[4]}') returning id",
            TestDatabase.OwnerConnection);

    private async Task<JsonNode> OkAsync(int caller, string path)
    {
        var answer = await kit.SendAsync(caller, HttpMethod.Get, path);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        return answer.Json!;
    }
}
