using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.StudentMatrixTests;

namespace Tsr.Db.Tests;

/// <summary>
/// The rows behind the Conduction report's figures (issue 416): GET /reports/conduction answers every class week of its window. FIG-R1 (same rows as the figure), R3 (the days counted),
/// R7 (the names are offered only to a caller the names route would answer).
/// </summary>
public sealed class ConductionRowsTests
{
    private const int Super = 929101;
    private const int Coordinator = 929102;
    private const int Reader = 929103;
    private const int TeachingReader = 929104;
    private const int GentsAdmin = 929105;
    private const int Teacher = 929106;

    // 201 and 202 in the coordinator's city; 203 elsewhere; 204 elsewhere, taught by TeachingReader.
    private const string Report = "/reports/conduction?year=2025&week=45";

    private static readonly string[] WeekFields =
        ["classId", "level", "class", "teacher", "status", "conductedOn", "reason", "duration", "attendance", "registered", "extra"];

    private static readonly int[] Classes = [201, 202, 203, 204];

    private MembershipTestKit kit = null!;

    private static readonly string[] AbuzarClasses = ["CR-G-2", "CR-G-4"];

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
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (2, 'AZ', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3) "
            + "on conflict (id) do update set name = excluded.name, sort_order = excluded.sort_order");
        var super_ = await MembershipTestKit.AddMemberAsync(Super, "Cr Super", "1");
        var coordinator = await MembershipTestKit.AddMemberAsync(Coordinator, "Cr Coordinator", "1");
        var reader = await MembershipTestKit.AddMemberAsync(Reader, "Cr Reader", "1");
        var teachingReader = await MembershipTestKit.AddMemberAsync(TeachingReader, "Cr Teaching Reader", "1");
        var gentsAdmin = await MembershipTestKit.AddMemberAsync(GentsAdmin, "Cr Gents Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Cr Teacher", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({super_}, 1), ({coordinator}, 5), ({gentsAdmin}, 3); "
            + $"insert into access.user_permissions (user_id, permission) values ({coordinator}, 'reports:read:all'), ({reader}, 'reports:read:all'), ({teachingReader}, 'reports:read:all'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'cr'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (1, 'city', false, 'Mxville')");
        await WorldAsync();
    }

    /// <summary>The window of week 45 of 2025 is 26 October to 6 December (six weeks).</summary>
    private static async Task WorldAsync()
    {
        await ClassAsync(201, "CR-G-1", 1, 1, Teacher);
        await ClassAsync(202, "CR-G-2", 2, 1, Teacher);
        await ClassAsync(203, "CR-G-3", 1, 1, Teacher, city: "Crother");
        await ClassAsync(204, "CR-G-4", 2, 1, TeachingReader, city: "Crother");
        await TestDatabase.ExecuteAsync("update classes.classes set started_on = date '2025-11-10' where id = 202");
        await EnrolAsync(201, Reader, "2025-01-06");

        foreach (var classId in Classes)
        {
            await HeldAsync(classId, "2025-11-17", attendance: 1, duration: 40);
        }

        await HeldAsync(201, "2025-11-10", attendance: 7, duration: 45);
        await HeldAsync(201, "2025-11-13", attendance: 5, duration: 30);
        await SessionAsync(201, Teacher, "2025-11-03", held: false);
        await HeldAsync(202, "2025-11-24", attendance: 2, duration: 50);
        await SessionAsync(204, TeachingReader, "2025-10-28", held: false, deleted: true);
        // A session not held stores no one present (ConductionWriter).
        await TestDatabase.ExecuteAsync("update classes.class_sessions set attendance = 0 where conducted = 0");
    }

    [Test]
    public async Task TC_FIG_R1_15_Every_class_figure_equals_the_count_over_its_rows()
    {
        var answer = await OkAsync(Super, Report);

        AssertFiguresMatchRows(answer);
        Assert.That(answer["classes"]!.AsArray(), Has.Count.EqualTo(4));
        Assert.That(RowsOf(answer, "CR-G-1"), Has.Count.EqualTo(7), "six weeks, one of them with two sessions");
        Assert.That(RowsOf(answer, "CR-G-2"), Has.Count.EqualTo(3), "began in the middle of the window");
        Assert.That(((string?)answer["periodFrom"], (string?)answer["periodTo"]), Is.EqualTo(("2025-10-26", "2025-12-06")));
        Assert.That(
            RowsOf(answer, "CR-G-1").Select(r => ((string?)r["from"], (string?)r["to"])).First(),
            Is.EqualTo(("2025-10-26", "2025-11-01")));
    }

    [Test]
    public async Task TC_FIG_R1_16_The_level_narrows_rows_as_it_narrows_classes()
    {
        var answer = await OkAsync(Super, Report + "&level=ABUZAR");

        AssertFiguresMatchRows(answer);
        Assert.That(answer["rows"]!.AsArray().Select(r => (string?)r!["class"]).Distinct(), Is.EquivalentTo(AbuzarClasses));
    }

    [Test]
    public async Task TC_FIG_R1_17_The_weeks_list_keeps_its_fields_and_its_rows()
    {
        var answer = await OkAsync(Super, Report);

        var lastWeek = answer["lastWeek"]!.AsArray().Select(r => r!.AsObject()).ToList();
        Assert.That(lastWeek, Has.Count.EqualTo(4), "202 began after that week began");
        Assert.That(lastWeek.SelectMany(r => r.Select(p => p.Key)).Distinct(), Is.EqualTo(WeekFields));
        var sameWeek = answer["rows"]!.AsArray().Select(r => r!.AsObject()).Where(r => (string?)r["from"] == "2025-11-09").ToList();
        Assert.That(
            lastWeek.Select(r => string.Join('|', WeekFields.Select(f => r[f]?.ToJsonString()))),
            Is.EqualTo(sameWeek.Select(r => string.Join('|', WeekFields.Select(f => r[f]?.ToJsonString())))));
    }

    [TestCase(Super, new[] { 201, 202, 203, 204 })]
    [TestCase(GentsAdmin, new[] { 201, 202, 203, 204 })]
    [TestCase(Coordinator, new[] { 201, 202 })]
    [TestCase(Reader, new int[0])]
    [TestCase(TeachingReader, new[] { 204 })]
    public async Task TC_FIG_R7_11_A_session_id_is_set_exactly_where_the_names_route_answers(int caller, int[] reached)
    {
        var sessions = await TestDatabase.ScalarAsync<string>(
            "select string_agg(class_id || ':' || id || ':' || to_char(conducted_on, 'YYYY-MM-DD'), ',') from classes.class_sessions", TestDatabase.OwnerConnection);

        var rows = (await OkAsync(caller, Report))["rows"]!.AsArray().Select(r => r!).ToList();

        Assert.That(rows.Select(r => (int)r["classId"]!).Distinct(), Is.EquivalentTo(Classes), "every class is in the report");
        foreach (var session in sessions!.Split(',').Select(s => s.Split(':')))
        {
            var classId = int.Parse(session[0], CultureInfo.InvariantCulture);
            var id = int.Parse(session[1], CultureInfo.InvariantCulture);
            var row = rows.Single(r => (int)r["classId"]! == classId && (string?)r["conductedOn"] == session[2]);
            var names = await kit.SendAsync(caller, HttpMethod.Get, $"/classes/{classId}/conduction/{id}");
            var expected = reached.Contains(classId);
            Assert.That(names.Status, Is.EqualTo(expected ? HttpStatusCode.OK : HttpStatusCode.Forbidden), names.Body);
            Assert.That((int?)row["attendanceSessionId"], Is.EqualTo(expected ? id : (int?)null), $"class {classId}, {session[2]}");
        }

        Assert.That(rows.Where(r => (string?)r["status"] == "Not Filled").Select(r => r["attendanceSessionId"]), Is.All.Null);
    }

    [Test]
    public async Task TC_FIG_R1_18_The_names_are_offered_only_where_they_number_the_figure()
    {
        var equal = await HeldAsync(203, "2025-11-10", attendance: 2, duration: 40);
        var fewer = await HeldAsync(204, "2025-11-10", attendance: 2, duration: 40);
        await TestDatabase.ExecuteAsync(
            $"delete from classes.class_attendance where id = (select min(id) from classes.class_attendance where session_id = {fewer} and present = 1)");

        var rows = (await OkAsync(Super, Report))["rows"]!.AsArray().Select(r => r!).Where(r => (string?)r["conductedOn"] == "2025-11-10").ToList();
        var offered = rows.Single(r => (int)r["classId"]! == 203);
        var refused = rows.Single(r => (int)r["classId"]! == 204);
        var names = await OkAsync(Super, $"/classes/203/conduction/{equal}");

        Assert.That(((int?)offered["attendance"], (int?)offered["attendanceSessionId"]), Is.EqualTo(((int?)2, (int?)equal)));
        Assert.That(names["attendance"]!.AsArray().Count(a => (bool)a!["present"]!), Is.EqualTo(2), "an absent mark is listed and not counted");
        Assert.That(((int?)refused["attendance"], (int?)refused["attendanceSessionId"]), Is.EqualTo(((int?)2, (int?)null)), "one mark is gone and the stored figure stayed");
    }

    [Test]
    public async Task TC_FIG_R7_12_A_gents_admin_reading_the_ladies_report_is_offered_no_names()
    {
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_permissions (user_id, permission) select user_id, 'reports:read:all' from access.user_roles where roleid = 3");
        await ClassAsync(205, "CR-L-5", 1, 2, Teacher);
        var session = await HeldAsync(205, "2025-11-10", attendance: 2, duration: 40);

        var answer = await OkAsync(GentsAdmin, Report + "&gender=2");
        var names = await kit.SendAsync(GentsAdmin, HttpMethod.Get, $"/classes/205/conduction/{session}");

        var rows = answer["rows"]!.AsArray().Select(r => r!).ToList();
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows.Select(r => (int)r["classId"]!), Is.All.EqualTo(205));
        Assert.That(rows.Select(r => r["attendanceSessionId"]), Is.All.Null);
        Assert.That(names.Status, Is.EqualTo(HttpStatusCode.Forbidden), names.Body);
    }

    private static List<JsonNode> RowsOf(JsonNode answer, string code) => [.. answer["rows"]!.AsArray().Select(r => r!).Where(r => (string?)r["class"] == code)];

    private static void AssertFiguresMatchRows(JsonNode answer)
    {
        var classes = answer["classes"]!.AsArray().Select(c => c!).ToList();
        Assert.That(answer["rows"]!.AsArray().Select(r => (string?)r!["class"]).Distinct(), Is.EquivalentTo(classes.Select(c => (string?)c["class"])));
        foreach (var figures in classes)
        {
            var code = (string)figures["class"]!;
            var rows = RowsOf(answer, code);
            var held = rows.Where(r => (string?)r["status"] == "Yes").ToList();
            Assert.That(
                (rows.Count, held.Count, rows.Count(r => (string?)r["status"] == "Not Filled"), rows.Count(r => (string?)r["status"] == "No"), held.Sum(r => (int?)r["attendance"] ?? 0)),
                Is.EqualTo(((int)figures["expected"]!, (int)figures["conducted"]!, (int)figures["notFilled"]!, (int)figures["notConducted"]!, (int)figures["attendance"]!)),
                code);
        }
    }

    /// <summary>A held session with its marks, as the app records it: as many present as the stored figure, and one absent.</summary>
    private static async Task<int> HeldAsync(int classId, string day, int attendance, int duration)
    {
        var session = await TestDatabase.ScalarAsync<int>(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, attendance, duration, created_by) "
            + $"values ({classId}, {Teacher}, date '{day}', 1, {attendance}, {duration}, {Super}) returning id",
            TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_attendance (session_id, token, present) "
            + $"select {session}, 929200 + g, case when g <= {attendance} then 1 else 0 end from generate_series(1, {attendance + 1}) g");
        return session;
    }

    private async Task<JsonNode> OkAsync(int caller, string path)
    {
        var answer = await kit.SendAsync(caller, HttpMethod.Get, path);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        return answer.Json!;
    }
}
