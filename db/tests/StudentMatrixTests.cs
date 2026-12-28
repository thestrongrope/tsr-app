using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Tsr.Platform.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// The Student Matrix (issue 176, capability student-matrix.md): GET /reports/student-matrix and its download. The clock is fixed at a day D, and every date is built from D, never a literal;
/// the rows are made here and never loaded from matrix-fixtures.sql. The contract (Hurl) is domains/classes/spec/tests/report-student-matrix*.hurl.
/// </summary>
public sealed partial class StudentMatrixTests
{
    private const int Super = 929001;
    private const int GentsAdmin = 929002;
    private const int Teacher = 929011;
    private const int Alpha = 929021;
    private const string Screen = "/reports/student-matrix";
    private const string Download = "/reports/student-matrix/download";
    private const string Failed = "The Student Matrix could not be loaded. Try again.";

    private static readonly DateOnly Today = new(2026, 6, 15);
    private static readonly string[] Headers =
        ["Token", "Name", "Level", "Class", "Teacher", "Attendance %", "MCQs attempted %", "MCQ score %", "Teaches", "Conduction %"];

    private static readonly string[] GentsSees = ["MX-G-1", "MX-L-1", "AYD1"];
    private static readonly string[] SuperSees = ["MX-G-1", "MX-L-1", "AYD1", "MX-L-2"];

    private readonly FakePdfRenderer renderer = new();
    private readonly CapturedLogs logs = new();
    private MembershipTestKit kit = null!;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakePdfRenderer : IPdfRenderer
    {
        public string? Html { get; private set; }

        public int Portrait { get; private set; }

        public Task<Result<byte[]>> RenderAsync(string html, CancellationToken ct)
        {
            Html = html;
            return Task.FromResult(Result.Ok(Encoding.ASCII.GetBytes("%PDF-fake")));
        }

        public Task<Result<byte[]>> RenderPortraitAsync(string html, CancellationToken ct)
        {
            Portrait++;
            return RenderAsync(html, ct);
        }
    }

    private sealed class CapturedLogs : ILoggerProvider
    {
        private readonly List<string> lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (lines)
                {
                    return [.. lines];
                }
            }
        }

        public void Clear()
        {
            lock (lines)
            {
                lines.Clear();
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturedLogs owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel))
                {
                    return;
                }

                lock (owner.lines)
                {
                    owner.lines.Add(formatter(state, exception));
                }
            }
        }
    }

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services =>
    {
        services.AddSingleton<TimeProvider>(new FixedClock(new DateTimeOffset(Today.Year, Today.Month, Today.Day, 12, 0, 0, TimeSpan.Zero)));
        services.AddSingleton<IPdfRenderer>(renderer);
        services.AddLogging(builder => builder.AddProvider(logs));
    });

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade; "
            + "truncate assessment.spot_quiz_responses, assessment.spot_quiz_questions, assessment.spot_quiz_submissions, assessment.spot_quizzes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade; "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (2, 'AZ', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3) "
            + "on conflict (id) do update set name = excluded.name, sort_order = excluded.sort_order");
        var super_ = await MembershipTestKit.AddMemberAsync(Super, "Mx Super", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({super_}, 1)");
    }

    [TearDown]
    public Task RestoreViewAsync() => TestDatabase.ExecuteAsync(
        "do $$ begin if to_regclass('assessment.v_quizzes_hidden') is not null then alter view assessment.v_quizzes_hidden rename to v_quizzes; end if; end $$; "
        + "delete from classes.class_levels where id = 9");

    [Test]
    public async Task TC_MATRIX_V_01_The_quizzes_view_ends_with_deactivated_at_and_the_api_role_can_read_it()
    {
        var columns = await TestDatabase.ScalarAsync<string>(
            "select string_agg(column_name::text, ',' order by ordinal_position) from information_schema.columns where table_schema = 'assessment' and table_name = 'v_quizzes'",
            TestDatabase.OwnerConnection);
        Assert.That(columns, Is.EqualTo("quiz_id,class_id,topic,published_at,max_marks,name,deactivated_at,mcq_code"));

        var rows = await TestDatabase.ScalarAsync<long>("select count(deactivated_at) from assessment.v_quizzes", TestDatabase.AppConnection);
        Assert.That(rows, Is.GreaterThanOrEqualTo(0));
    }

    [Test]
    public async Task TC_MATRIX_R1_02_A_guest_account_is_refused_Registration_incomplete_and_a_signed_out_caller_is_told_401_before_the_period()
    {
        await MembershipTestKit.AddMemberAsync(0, "Mx Guest");

        var screen = await kit.SendAsync(0, HttpMethod.Get, Screen);
        var file = await kit.SendAsync(0, HttpMethod.Get, Download + "?format=xlsx");
        var signedOut = await kit.SendUnsignedAsync(HttpMethod.Get, Screen + "?months=7");

        Assert.That((screen.Status, screen.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "Registration incomplete")));
        Assert.That((file.Status, file.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "Registration incomplete")));
        Assert.That(signedOut.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    [TestCase("?months%5B%5D=3&months=6")]
    [TestCase("?months%5B0%5D=3")]
    [TestCase("?months%5Bx%5D=3&months=6")]
    public async Task TC_MATRIX_R3_02_A_months_array_key_is_refused_whatever_follows_it(string query)
    {
        var answer = await kit.SendAsync(Super, HttpMethod.Get, Screen + query);

        Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "months must be 3, 6 or 12")));
    }

    [Test]
    public async Task TC_MATRIX_R5_02_A_gender_administrator_with_an_assigned_class_sees_both_and_the_demo_class_and_a_super_administrator_sees_every_gender()
    {
        var admin = await MembershipTestKit.AddMemberAsync(GentsAdmin, "Mx Gents Admin", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 3); "
            + $"insert into access.user_permissions (user_id, permission) values ({admin}, 'reports:read:assigned'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {GentsAdmin}, 2, 'mx'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (1, 'city', false, 'Mxassigned')");
        await ClassAsync(101, "MX-G-1", 2, 1, null);
        await ClassAsync(102, "MX-L-1", 2, 2, null, city: "Mxassigned");
        await ClassAsync(103, "AYD1", 2, 1, null);
        await ClassAsync(104, "MX-L-2", 2, 2, null);
        foreach (var (cls, token) in new[] { (101, 929031), (102, 929032), (103, 929033), (104, 929034) })
        {
            await MembershipTestKit.AddMemberAsync(token, "Mx Student " + token, "1");
            await EnrolAsync(cls, token, null);
        }

        var seen = Classes(await kit.SendAsync(GentsAdmin, HttpMethod.Get, Screen));
        var all = Classes(await kit.SendAsync(Super, HttpMethod.Get, Screen));

        Assert.That(seen, Is.EquivalentTo(GentsSees));
        Assert.That(all, Is.EquivalentTo(SuperSees));
    }

    private const int Coach = 929061;
    private const int ClassAdmin = 929062;
    private const int PlainStudent = 929063;

    private static readonly string[] TeacherRows = ["929071", "929072"];
    private static readonly int[] NotTeachers = [ClassAdmin, PlainStudent];
    private static readonly string[] OtherReports = ["/reports/students", "/reports/pending", "/reports/summary"];
    private static readonly string[] CoordinatorSees = ["MX-T-1", "MX-T-2", "MX-O-1"];

    private static async Task<(string Own1, string Own2)> TeacherWorldAsync()
    {
        await MembershipTestKit.AddMemberAsync(Coach, "Mx Coach", "1");
        await MembershipTestKit.AddMemberAsync(ClassAdmin, "Mx ClassAdmin", "1");
        await MembershipTestKit.AddMemberAsync(PlainStudent, "Mx Plain", "1");
        await ClassAsync(101, "MX-T-1", 1, 1, Coach);
        await ClassAsync(102, "MX-T-2", 2, 1, Coach);
        await ClassAsync(103, "MX-O-1", 1, 1, null);
        await ClassAsync(104, "MX-I-1", 1, 1, Coach, status: "I");
        foreach (var (cls, token) in new[] { (101, 929071), (102, 929072), (103, 929073), (104, 929074) })
        {
            await MembershipTestKit.AddMemberAsync(token, "Mx Pupil " + token, "1");
            await EnrolAsync(cls, token, null);
        }

        await EnrolAsync(103, ClassAdmin, null);
        await TestDatabase.ExecuteAsync($"update classes.class_students set mcq_admin = 1 where class_id = 103 and token_no = {ClassAdmin}");
        return ("MX-T-1", "MX-T-2");
    }

    [Test]
    public async Task TC_MATRIX_R30_02_A_teacher_sees_only_the_students_of_the_active_classes_they_teach()
    {
        var (own1, own2) = await TeacherWorldAsync();

        var rows = RowsOf(await kit.SendAsync(Coach, HttpMethod.Get, Screen));

        Assert.That(rows.Select(r => (string?)r["class"]), Is.EquivalentTo([own1, own2]));
        Assert.That(rows.Select(r => (string?)r["token"]), Is.EquivalentTo(TeacherRows));
    }

    [Test]
    public async Task TC_MATRIX_R30_04_A_teacher_of_a_class_of_any_level_sees_its_students_with_their_figures_and_a_coordinator_still_does_not()
    {
        await TeacherWorldAsync();
        await ClassAsync(105, "MX-M-1", 3, 1, Coach);
        await MembershipTestKit.AddMemberAsync(929075, "Mx Miqdad Pupil", "1");
        await EnrolAsync(105, 929075, Ago(30));
        await AttendAsync(await SessionAsync(105, Coach, Ago(5)), 929075);
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_permissions (user_id, permission) select id, 'reports:read:all' from identity.users where token = {Super}");

        var mine = RowsOf(await kit.SendAsync(Coach, HttpMethod.Get, Screen)).Single(r => (string?)r["token"] == "929075");
        var wide = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen));

        Assert.That((string?)mine["level"], Is.EqualTo("MIQDAD"));
        Assert.That((int?)mine["attendance"], Is.EqualTo(100));
        Assert.That(wide.Select(r => (string?)r["token"]), Does.Not.Contain("929075"));
    }

    [Test]
    public async Task TC_MATRIX_R30_03_A_teacher_of_one_class_sees_nothing_of_a_class_they_do_not_teach()
    {
        await TeacherWorldAsync();
        await TestDatabase.ExecuteAsync("update classes.classes set teacher = null where id = 102");

        var classes = Classes(await kit.SendAsync(Coach, HttpMethod.Get, Screen));

        Assert.That(classes, Is.EqualTo(["MX-T-1"]));
    }

    [Test]
    public async Task TC_MATRIX_R31_01_The_download_obeys_the_same_filter_and_the_months()
    {
        await TeacherWorldAsync();

        var file = await kit.DownloadAsync(Coach, Download + "?format=xlsx&months=3");
        var bad = await kit.SendAsync(Coach, HttpMethod.Get, Screen + "?months=7");

        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK));
        using var book = file.Workbook();
        var tokens = book.Worksheets.First().RowsUsed().Skip(3).Select(r => r.Cell(1).GetString()).ToList();
        Assert.That(tokens, Is.EquivalentTo(TeacherRows));
        Assert.That(bad.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    [Test]
    public async Task TC_MATRIX_R32_01_A_teachers_rows_carry_the_same_figures_and_the_teaches_column_as_a_coordinators()
    {
        await TeacherWorldAsync();
        await AttendAsync(await SessionAsync(101, Coach, Ago(5)), 929071);

        var mine = RowsOf(await kit.SendAsync(Coach, HttpMethod.Get, Screen)).Single(r => (string?)r["token"] == "929071");
        var theirs = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen)).Single(r => (string?)r["token"] == "929071");

        Assert.That(mine.ToJsonString(), Is.EqualTo(theirs.ToJsonString()));
    }

    [Test]
    public async Task TC_MATRIX_R33_01_A_member_who_does_not_teach_is_refused_a_class_admin_and_a_plain_student_alike()
    {
        await TeacherWorldAsync();
        await EnrolAsync(103, PlainStudent, null);

        foreach (var who in NotTeachers)
        {
            var screen = await kit.SendAsync(who, HttpMethod.Get, Screen);
            var file = await kit.DownloadAsync(who, Download + "?format=xlsx");
            Assert.That((screen.Status, screen.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "You do not have permission to do that")), who.ToString(CultureInfo.InvariantCulture));
            Assert.That(file.Status, Is.EqualTo(HttpStatusCode.Forbidden), who.ToString(CultureInfo.InvariantCulture));
        }
    }

    [Test]
    public async Task TC_MATRIX_R34_01_Teaching_an_inactive_class_alone_gives_nothing()
    {
        await TeacherWorldAsync();
        await TestDatabase.ExecuteAsync("update classes.classes set status = 'I' where id in (101, 102)");

        var answer = await kit.SendAsync(Coach, HttpMethod.Get, Screen);

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task TC_MATRIX_R35_01_A_teacher_is_refused_every_other_report()
    {
        await TeacherWorldAsync();

        foreach (var path in OtherReports)
        {
            var answer = await kit.SendAsync(Coach, HttpMethod.Get, path);
            Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.Forbidden), path);
        }
    }

    [Test]
    public async Task TC_MATRIX_R37_01_A_coordinator_who_also_teaches_keeps_the_coordinators_reach()
    {
        await TeacherWorldAsync();
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_permissions (user_id, permission) select id, 'reports:read:all' from identity.users where token = {Coach}");

        var classes = Classes(await kit.SendAsync(Coach, HttpMethod.Get, Screen));

        Assert.That(classes, Is.EquivalentTo(CoordinatorSees));
    }

    private const int Lead = 929065;
    private const int IdleLead = 929066;
    private const string Own = Screen + "?students=own";

    /// <summary>A coordinator assigned MX-O-1 (SALMAN) who teaches MX-M-1 (MIQDAD); a second one assigned the same class who teaches nothing.</summary>
    private static async Task LeadWorldAsync()
    {
        var rule = 0;
        foreach (var token in new[] { Lead, IdleLead })
        {
            var id = await MembershipTestKit.AddMemberAsync(token, "Mx Lead " + token, "1");
            rule++;
            await TestDatabase.ExecuteAsync(
                $"insert into access.user_roles (user_id, roleid) values ({id}, 5); "
                + $"insert into access.class_access_rules (id, token, gender, note) values ({rule}, {token}, 1, 'mx'); "
                + $"insert into access.class_access_rule_conditions (rule_id, field, negate, value) values ({rule}, 'city', false, 'Mxassigned')");
        }

        await ClassAsync(101, "MX-O-1", 1, 1, null, city: "Mxassigned");
        await ClassAsync(105, "MX-M-1", 3, 1, Lead);
        await MembershipTestKit.AddMemberAsync(929073, "Mx Assigned Pupil", "1");
        await EnrolAsync(101, 929073, Ago(30));
        await MembershipTestKit.AddMemberAsync(929075, "Mx Taught Pupil", "1");
        await EnrolAsync(105, 929075, Ago(30));
        await AttendAsync(await SessionAsync(105, Lead, Ago(5)), 929075);
    }

    [Test]
    public async Task TC_MATRIX_R41_01_A_coordinator_who_teaches_asks_for_their_own_and_gets_only_the_taught_class_at_its_level()
    {
        await LeadWorldAsync();

        var row = RowsOf(await kit.SendAsync(Lead, HttpMethod.Get, Own)).Single();

        Assert.That(((string?)row["token"], (string?)row["class"], (string?)row["level"]), Is.EqualTo(("929075", "MX-M-1", "MIQDAD")));
        Assert.That((bool)row["conductionOpens"]!, Is.False);
    }

    [Test]
    public async Task TC_MATRIX_R41_02_The_download_of_their_own_holds_the_rows_of_the_screen()
    {
        await LeadWorldAsync();

        var file = await kit.DownloadAsync(Lead, Download + "?format=xlsx&students=own");

        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK));
        using var book = file.Workbook();
        var tokens = book.Worksheets.First().RowsUsed().Skip(3).Select(r => r.Cell(1).GetString()).ToList();
        Assert.That(tokens, Is.EqualTo((string[])["929075"]));
    }

    [Test]
    public async Task TC_MATRIX_R41_04_Own_is_refused_to_whoever_teaches_nothing_on_all_three_routes()
    {
        await LeadWorldAsync();
        await MembershipTestKit.AddMemberAsync(ClassAdmin, "Mx ClassAdmin", "1");
        await EnrolAsync(101, ClassAdmin, null);
        await TestDatabase.ExecuteAsync($"update classes.class_students set mcq_admin = 1 where token_no = {ClassAdmin}");

        foreach (var who in new[] { Super, IdleLead, ClassAdmin })
        {
            foreach (var path in new[] { Own, Download + "?format=xlsx&students=own", $"{Screen}/929073/rows?class_id=101&students=own" })
            {
                var answer = await kit.SendAsync(who, HttpMethod.Get, path);
                Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "You do not have permission to do that")), who + " " + path);
            }
        }
    }

    [Test]
    [TestCase("students=all")]
    [TestCase("students=OWN")]
    [TestCase("students=own&students=own")]
    [TestCase("students=&students=")]
    [TestCase("students%5B%5D=own")]
    [TestCase("students=own&students%5B0%5D=own")]
    public async Task TC_MATRIX_R41_05_Any_other_students_is_422_before_the_period_and_the_class_and_after_the_permission(string query)
    {
        await LeadWorldAsync();
        await MembershipTestKit.AddMemberAsync(PlainStudent, "Mx Plain", "1");

        foreach (var path in new[] { $"{Screen}?months=7&{query}", $"{Download}?format=xlsx&{query}", $"{Screen}/929073/rows?{query}" })
        {
            var answer = await kit.SendAsync(Lead, HttpMethod.Get, path);
            var refused = await kit.SendAsync(PlainStudent, HttpMethod.Get, path);
            Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "students must be own")), path);
            Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden), path);
        }
    }

    [Test]
    public async Task TC_MATRIX_R41_06_A_class_or_a_teacher_added_to_the_request_changes_nothing()
    {
        await LeadWorldAsync();

        var plain = await kit.SendAsync(Lead, HttpMethod.Get, Own);
        var added = await kit.SendAsync(Lead, HttpMethod.Get, $"{Own}&class_id=101&classId=101&token={IdleLead}&teacher={IdleLead}&gender=2");

        Assert.That(added.Body, Is.EqualTo(plain.Body));
        Assert.That(RowsOf(plain), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TC_MATRIX_R37_03_Without_students_or_with_it_empty_the_coordinator_gets_the_answer_of_today()
    {
        await LeadWorldAsync();

        var plain = await kit.SendAsync(Lead, HttpMethod.Get, Screen);
        var empty = await kit.SendAsync(Lead, HttpMethod.Get, Screen + "?students=");

        Assert.That(Classes(plain), Is.EqualTo((string[])["MX-O-1"]));
        Assert.That(empty.Body, Is.EqualTo(plain.Body));
    }

    [Test]
    public async Task TC_MATRIX_R8_02_The_window_starts_at_the_later_of_the_period_start_and_the_joining_day()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        var members = new (int Token, string Name, string? Joined)[]
        {
            (929041, "Mx NoDay", null), (929042, "Mx Future", Ago(-1)), (929043, "Mx Before", Ago(366)), (929044, "Mx Recent", Ago(5)),
        };
        foreach (var (token, name, joined) in members)
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
            await EnrolAsync(101, token, joined);
            await AttendAsync(await SessionAsync(101, Teacher, Ago(366)), token);
        }

        var middle = await SessionAsync(101, Teacher, Ago(365));
        var recent = await SessionAsync(101, Teacher, Ago(3));
        await AttendAsync(recent, 929044);
        await AttendAsync(middle, 929044, present: false);

        var rows = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen));

        Assert.That(Attendance(rows, "Mx NoDay"), Is.EqualTo(0), "from the period start: two held sessions, he was present at the one before it");
        Assert.That(Attendance(rows, "Mx Before"), Is.EqualTo(0), "joined the day before the period start: counts from the period start");
        Assert.That(Attendance(rows, "Mx Future"), Is.Null, "joined after today: nothing to count");
        Assert.That(Attendance(rows, "Mx Recent"), Is.EqualTo(100), "from the joining day: only the session of three days ago");
    }

    [Test]
    public async Task TC_MATRIX_R10_02_A_blank_teacher_name_is_null_a_missing_member_name_is_empty_and_teacher_and_member_number_zero_join_no_guest_account()
    {
        await MembershipTestKit.AddMemberAsync(Teacher, string.Empty, "1");
        await ClassAsync(101, "MX-G-1", 2, 1, Teacher);
        await ClassAsync(102, "MX-G-2", 2, 1, 0);
        await MembershipTestKit.AddMemberAsync(929021, "Mx Named", "1");
        await TestDatabase.ExecuteAsync("insert into identity.users (token, email, firebase_uid) values (929022, 'mx.929022@example.invalid', 'uid-929022')");
        await MembershipTestKit.AddMemberAsync(929023, "Mx Of Class Two", "1");
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email, firebase_uid) values (0, 'guest1@example.invalid', 'uid-guest1'), (0, 'guest2@example.invalid', 'uid-guest2'); "
            + "insert into membership.member_profiles (user_id, name) select id, 'Mx Guest ' || id from identity.users where token = 0");
        await EnrolAsync(101, 929021, null);
        await EnrolAsync(101, 929022, null);
        await EnrolAsync(102, 929023, null);
        await EnrolAsync(102, 0, null);

        var rows = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen));

        var named = rows.Single(r => (string?)r["token"] == "929021");
        var unnamed = rows.Single(r => (string?)r["token"] == "929022");
        Assert.That((string?)named["teacher"], Is.Null, "a teacher whose name is empty");
        Assert.That((string?)unnamed["name"], Is.EqualTo(string.Empty), "a member with no profile row");
        var second = rows.Where(r => (string?)r["class"] == "MX-G-2").ToList();
        Assert.That(second, Has.Count.EqualTo(1), "one row per student, no guest account joined");
        Assert.That((string?)second[0]["teacher"], Is.Null);
        Assert.That(rows.Select(r => (string?)r["token"]), Does.Not.Contain("0"));
        Assert.That(rows.Select(r => (string?)r["name"]), Has.None.StartsWith("Mx Guest"));
        Assert.That(rows.Select(r => (string?)r["teacher"]), Has.None.StartsWith("Mx Guest"));
    }

    [Test]
    public async Task TC_MATRIX_R12_02_Held_sessions_count_from_the_window_start_to_today_in_this_class_with_the_member_present()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await ClassAsync(102, "MX-G-3", 2, 1, null);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await EnrolAsync(101, Alpha, Ago(400));
        var start = await SessionAsync(101, Teacher, Ago(365));
        var before = await SessionAsync(101, Teacher, Ago(366));
        var today = await SessionAsync(101, Teacher, Ago(0));
        var tomorrow = await SessionAsync(101, Teacher, Ago(-1));
        var other = await SessionAsync(102, Teacher, Ago(0));
        await AttendAsync(start, Alpha);
        await AttendAsync(before, Alpha);
        await AttendAsync(today, Alpha, present: false);
        await AttendAsync(tomorrow, Alpha);
        await AttendAsync(other, Alpha);

        var rows = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen));

        Assert.That(Attendance(rows, "Mx Alpha"), Is.EqualTo(50), "held on the first and the last day count; one present of two");
    }

    [Test]
    public async Task TC_MATRIX_R13_02_Quizzes_count_from_the_window_start_to_the_end_of_today_and_an_empty_submission_is_not_an_attempt()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await EnrolAsync(101, Alpha, Ago(400));
        var first = await QuizAsync(101, Ago(365) + " 00:00:00", 1);
        var last = await QuizAsync(101, Ago(0) + " 23:59:00", 1);
        var empty = await QuizAsync(101, Ago(10) + " 10:00:00", 1);
        var tomorrow = await QuizAsync(101, Ago(-1) + " 00:00:00", 1);
        var before = await QuizAsync(101, Ago(366) + " 23:59:00", 1);
        var off = await QuizAsync(101, Ago(20) + " 10:00:00", 1, deactivated: true);
        await AnswerAsync(first, Alpha, correct: true);
        await AnswerAsync(last, Alpha, correct: false);
        await TestDatabase.ExecuteAsync($"insert into assessment.spot_quiz_submissions (spot_quiz_id, token) values ({empty}, {Alpha})");
        foreach (var quiz in new[] { tomorrow, before, off })
        {
            await AnswerAsync(quiz, Alpha, correct: true);
        }

        var row = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen)).Single();

        Assert.That((int?)row["mcqAttempted"], Is.EqualTo(67), "two of the three live quizzes in the window");
        Assert.That((int?)row["mcqScore"], Is.EqualTo(33), "one right answer of three questions");
    }

    /// <summary>Issue 371: an MCQ that is not a class's copy of a standard MCQ is not counted, answered or not.</summary>
    [Test]
    public async Task TC_STDMCQ_R4_01_Only_standard_MCQs_count_in_the_matrix()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await EnrolAsync(101, Alpha, Ago(400));
        var standard = await QuizAsync(101, Ago(30) + " 10:00:00", 2);
        var own = await QuizAsync(101, Ago(20) + " 10:00:00", 3, standard: false);
        await QuizAsync(101, Ago(10) + " 10:00:00", 5, standard: false);
        await AnswerAsync(standard, Alpha, correct: true);
        await AnswerAsync(own, Alpha, correct: true);

        var row = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen)).Single();

        Assert.That((int?)row["mcqAttempted"], Is.EqualTo(100), "the one standard MCQ, answered; the two others are not counted");
        Assert.That((int?)row["mcqScore"], Is.EqualTo(50), "one right answer of the standard MCQ's two questions");
    }

    [Test]
    public async Task TC_MATRIX_R15_02_Teaching_counts_a_session_in_any_class_from_the_period_start_and_not_a_deleted_one_or_one_of_a_missing_class()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await ClassAsync(102, "MX-G-3", 3, 1, null);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await EnrolAsync(101, Alpha, Ago(7));
        await SessionAsync(102, Alpha, Ago(60));
        await SessionAsync(102, Alpha, Ago(59), held: false);
        await SessionAsync(102, Alpha, Ago(61), deleted: true);
        await SessionAsync(102, Alpha, Ago(400));
        await SessionAsync(999, Alpha, Ago(62));

        var row = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen)).Single();

        Assert.That((string?)row["teaches"], Is.EqualTo("MIQDAD"));
        Assert.That((int?)row["conduction"], Is.EqualTo(50), "two sessions filed in the period, one held; the deleted one, the one before the period and the one of a missing class are not counted");
    }

    [Test]
    public async Task TC_MATRIX_R17_02_Two_levels_sharing_a_place_show_as_one_name()
    {
        await TestDatabase.ExecuteAsync("insert into classes.class_levels (id, code, name, sort_order) values (9, 'MXSH', 'MXSHARED', 2)");
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await ClassAsync(103, "MX-G-9", 9, 1, Alpha);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await EnrolAsync(101, Alpha, null);
        await SessionAsync(101, Alpha, Ago(10));

        var row = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen)).Single(r => (string?)r["class"] == "MX-G-2");

        Assert.That((string?)row["teaches"], Does.Match("^(ABUZAR|MXSHARED)$"));
    }

    [Test]
    public async Task TC_MATRIX_R22_01_More_than_20000_rows_is_a_refusal_counted_after_the_account_joins()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await BulkMembersAsync(101, 20001, 0);

        var screen = await kit.SendAsync(Super, HttpMethod.Get, Screen);
        var file = await kit.DownloadAsync(Super, Download + "?format=xlsx");

        Assert.That((screen.Status, screen.Detail), Is.EqualTo((HttpStatusCode.InternalServerError, Failed)));
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(file.ContentType, Does.StartWith("application/json"));
    }

    [Test]
    public async Task TC_MATRIX_R22_01_Twenty_thousand_rows_through_a_teacher_held_by_two_accounts_is_shown_and_one_more_is_not()
    {
        await MembershipTestKit.AddMemberAsync(Teacher, "Mx Teacher One", "1");
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email, firebase_uid) values (" + Teacher + ", 'mx.teacher.b@example.invalid', 'uid-teacher-b'); "
            + "insert into membership.member_profiles (user_id, name) select id, 'Mx Teacher Two' from identity.users where email = 'mx.teacher.b@example.invalid'");
        await ClassAsync(101, "MX-G-2", 2, 1, Teacher);
        await BulkMembersAsync(101, 10000, 0);

        var exact = await kit.SendAsync(Super, HttpMethod.Get, Screen);
        Assert.That(exact.Status, Is.EqualTo(HttpStatusCode.OK), exact.Body[..Math.Min(200, exact.Body.Length)]);
        Assert.That(exact.Json!["rows"]!.AsArray(), Has.Count.EqualTo(20000));

        await BulkMembersAsync(101, 1, 10000);
        var over = await kit.SendAsync(Super, HttpMethod.Get, Screen);
        Assert.That((over.Status, over.Detail), Is.EqualTo((HttpStatusCode.InternalServerError, Failed)));
    }

    [Test]
    public async Task TC_MATRIX_R23_01_A_load_that_fails_is_a_500_with_the_text_no_rows_no_file_and_a_log_line_with_the_exception_type_only()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await EnrolAsync(101, Alpha, null);
        await TestDatabase.ExecuteAsync("alter view assessment.v_quizzes rename to v_quizzes_hidden");
        logs.Clear();

        var screen = await kit.SendAsync(Super, HttpMethod.Get, Screen);
        var xlsx = await kit.DownloadAsync(Super, Download + "?format=xlsx");
        var pdf = await kit.DownloadAsync(Super, Download + "?format=pdf");
        await TestDatabase.ExecuteAsync("alter view assessment.v_quizzes_hidden rename to v_quizzes");

        Assert.That((screen.Status, screen.Detail), Is.EqualTo((HttpStatusCode.InternalServerError, Failed)));
        Assert.That(screen.Json!["rows"], Is.Null);
        foreach (var file in new[] { xlsx, pdf })
        {
            Assert.That(file.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
            Assert.That(file.ContentType, Does.StartWith("application/json"));
            Assert.That(file.Text, Does.Contain(Failed));
        }

        var logged = logs.Lines.Where(l => l.Contains("[student-matrix] load failed:", StringComparison.Ordinal)).ToList();
        Assert.That(logged, Is.Not.Empty);
        Assert.That(logged, Has.All.Contain("Exception"));
        Assert.That(string.Join(' ', logs.Lines), Does.Not.Contain("Mx Alpha"));
        Assert.That(logged, Has.None.Contain("v_quizzes"), "the exception's type is logged, not its message");
    }

    [Test]
    public async Task TC_MATRIX_R24_02_The_spreadsheet_rows_equal_the_screen_rows_in_order_field_for_field()
    {
        await SeedShowcaseAsync();

        var rows = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen));
        using var book = (await kit.DownloadAsync(Super, Download + "?format=xlsx")).Workbook();
        var sheet = book.Worksheet(1);

        Assert.That(rows, Has.Count.EqualTo(2));
        for (var i = 0; i < rows.Count; i++)
        {
            string[] expected =
            [
                Text(rows[i]["token"]), Text(rows[i]["name"]), Text(rows[i]["level"]), Text(rows[i]["class"]), Text(rows[i]["teacher"]), Text(rows[i]["attendance"]),
                Text(rows[i]["mcqAttempted"]), Text(rows[i]["mcqScore"]), Text(rows[i]["teaches"]), Text(rows[i]["conduction"]),
            ];
            var actual = Enumerable.Range(1, 10).Select(c => sheet.Cell(5 + i, c).GetString()).ToArray();
            Assert.That(actual, Is.EqualTo(expected), "row " + i);
        }
    }

    [Test]
    public async Task TC_MATRIX_R26_01_The_sheet_is_named_by_the_cut_title_and_holds_the_title_the_period_the_headers_and_the_rows_from_row_5()
    {
        await SeedShowcaseAsync();
        var from = Ago(365);
        var to = Ago(0);

        using var book = (await kit.DownloadAsync(Super, Download + "?format=xlsx")).Workbook();
        var sheet = book.Worksheet(1);

        Assert.That(sheet.Name, Is.EqualTo(("Student Matrix  " + from + " to " + to)[..31]));
        Assert.That(sheet.Cell("A1").GetString(), Is.EqualTo($"Student Matrix: {from} to {to}"));
        Assert.That(sheet.Cell("A2").IsEmpty(), Is.True);
        Assert.That(sheet.Cell("A3").GetString(), Is.EqualTo($"{from} to {to}"));
        Assert.That(Enumerable.Range(1, 10).Select(c => sheet.Cell(4, c).GetString()), Is.EqualTo(Headers));
        Assert.That(sheet.Cell("B5").GetString(), Is.EqualTo("=1+1 Mx Formula").Or.EqualTo("Mx Alpha"));
    }

    [Test]
    public async Task TC_MATRIX_R27_01_Text_cells_number_cells_no_cell_for_a_blank_and_no_formula()
    {
        await SeedShowcaseAsync();

        using var book = (await kit.DownloadAsync(Super, Download + "?format=xlsx")).Workbook();
        var sheet = book.Worksheet(1);
        var alpha = Enumerable.Range(5, 2).Single(r => sheet.Cell(r, 2).GetString() == "Mx Alpha");
        var formula = Enumerable.Range(5, 2).Single(r => sheet.Cell(r, 2).GetString() != "Mx Alpha");

        foreach (var column in new[] { 1, 2, 3, 4, 5, 9 })
        {
            Assert.That(sheet.Cell(alpha, column).DataType, Is.EqualTo(XLDataType.Text), "column " + column);
        }

        foreach (var column in new[] { 6, 7, 8, 10 })
        {
            Assert.That(sheet.Cell(alpha, column).DataType, Is.EqualTo(XLDataType.Number), "column " + column);
        }

        Assert.That(sheet.Cell(formula, 2).GetString(), Is.EqualTo("=1+1 Mx Formula"));
        Assert.That(sheet.Cell(formula, 2).HasFormula, Is.False);
        Assert.That(sheet.Cell(formula, 2).DataType, Is.EqualTo(XLDataType.Text));
        Assert.That(sheet.Cell(formula, 9).IsEmpty(), Is.True, "a blank value is no cell");
        Assert.That(sheet.Cell(formula, 10).IsEmpty(), Is.True, "a blank value is no cell");
    }

    [Test]
    public async Task TC_MATRIX_R28_01_The_title_the_period_and_the_headers_are_bold_and_every_column_has_a_width()
    {
        await SeedShowcaseAsync();

        var file = await kit.DownloadAsync(Super, Download + "?format=xlsx");
        using var book = file.Workbook();
        var sheet = book.Worksheet(1);
        using var zip = new ZipArchive(new MemoryStream(file.Bytes));
        using var xml = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var columns = await xml.ReadToEndAsync();

        Assert.That(sheet.Cell("A1").Style.Font.Bold, Is.True);
        Assert.That(sheet.Cell("A1").Style.Font.FontSize, Is.EqualTo(14));
        Assert.That(sheet.Cell("A3").Style.Font.Bold, Is.True);
        Assert.That(Enumerable.Range(1, 10).Select(c => sheet.Cell(4, c).Style.Font.Bold), Has.All.True);
        Assert.That(columns, Does.Contain("<cols>"));
        Assert.That(System.Text.RegularExpressions.Regex.Count(columns, "<col "), Is.EqualTo(10));
    }

    [Test]
    public async Task TC_MATRIX_R29_01_The_pdf_page_is_landscape_holds_the_title_the_period_one_table_with_the_headers_and_loads_nothing_outside()
    {
        await SeedShowcaseAsync();
        var portraitBefore = renderer.Portrait;

        var file = await kit.DownloadAsync(Super, Download + "?format=pdf");

        var html = renderer.Html!;
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain($"<h1>Student Matrix: {Ago(365)} to {Ago(0)}</h1>"));
        Assert.That(html, Does.Contain($"<h2>{Ago(365)} to {Ago(0)}</h2>"));
        Assert.That(System.Text.RegularExpressions.Regex.Count(html, "<table>"), Is.EqualTo(1));
        Assert.That(System.Text.RegularExpressions.Regex.Count(html, "<th>"), Is.EqualTo(10));
        Assert.That(html, Does.Contain("<td></td>"));
        foreach (var banned in new[] { "http:", "https:", "<img", "<link", "@import" })
        {
            Assert.That(html, Does.Not.Contain(banned));
        }

        Assert.That(renderer.Portrait, Is.EqualTo(portraitBefore), "landscape: no portrait call");
    }

    private static async Task SeedShowcaseAsync()
    {
        await MembershipTestKit.AddMemberAsync(Teacher, "Mx Teacher", "1");
        await ClassAsync(101, "MX-G-2", 2, 1, Teacher);
        await MembershipTestKit.AddMemberAsync(Alpha, "Mx Alpha", "1");
        await MembershipTestKit.AddMemberAsync(929028, "=1+1 Mx Formula", "1");
        await EnrolAsync(101, Alpha, Ago(400));
        await EnrolAsync(101, 929028, Ago(400));
        var held = await SessionAsync(101, Teacher, Ago(10));
        await SessionAsync(101, Alpha, Ago(11));
        await AttendAsync(held, Alpha);
        var quiz = await QuizAsync(101, Ago(5) + " 10:00:00", 2);
        await AnswerAsync(quiz, Alpha, correct: true);
        await TestDatabase.ExecuteAsync($"delete from classes.class_attendance where token = 929028");
    }

    private static string Ago(int days) => Today.AddDays(-days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Text(JsonNode? value) => value is null ? string.Empty : value.ToString();

    private static string N(int? value) => value is null ? "null" : value.Value.ToString(CultureInfo.InvariantCulture);

    private static List<JsonNode> RowsOf(MembershipTestKit.Reply reply)
    {
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body.Length > 300 ? reply.Body[..300] : reply.Body);
        return [.. reply.Json!["rows"]!.AsArray().Select(r => r!)];
    }

    private static List<string?> Classes(MembershipTestKit.Reply reply) => [.. RowsOf(reply).Select(r => (string?)r["class"]).Distinct()];

    private static int? Attendance(List<JsonNode> rows, string name) => (int?)rows.Single(r => (string?)r["name"] == name)["attendance"];

    internal static Task ClassAsync(int id, string code, int level, int gender, int? teacher, string status = "A", string city = "Mxville") =>
        TestDatabase.ExecuteAsync(
            "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, started_on, city) values "
            + $"({id}, '{code}', 1, 'mxl{id}', 'Class {id}', {level}, {N(teacher)}, {gender}, 'Offline', '{status}', {Super}, date '2025-01-06', '{city}')");

    internal static Task EnrolAsync(int classId, int token, string? joined) =>
        TestDatabase.ExecuteAsync(
            $"insert into classes.class_students (class_id, token_no, joined_on) values ({classId}, {token}, {(joined is null ? "null" : "date '" + joined + "'")})");

    internal static Task<int> SessionAsync(int classId, int teacher, string day, bool held = true, bool deleted = false) =>
        TestDatabase.ScalarAsync<int>(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by, deleted_at) values "
            + $"({classId}, {teacher}, date '{day}', {(held ? 1 : 0)}, {Super}, {(deleted ? "now()" : "null")}) returning id",
            TestDatabase.OwnerConnection);

    internal static Task AttendAsync(int session, int token, bool present = true) =>
        TestDatabase.ExecuteAsync($"insert into classes.class_attendance (session_id, token, present) values ({session}, {token}, {(present ? 1 : 0)})");

    internal static async Task<int> QuizAsync(int classId, string publishedUtc, int questions, bool deactivated = false, bool standard = true)
    {
        var id = await TestDatabase.ScalarAsync<int>(
            "insert into assessment.spot_quizzes (code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, created_by, created_at, deactivated_at) values "
            + $"('MXQ' || nextval(pg_get_serial_sequence('assessment.spot_quizzes', 'id')), {(standard ? "'MX-STD'" : "null")}, 1, 2, 'Mx quiz', {classId}, 1, timestamptz '{publishedUtc}+00', {Super}, {Super}, now(), "
            + $"{(deactivated ? "now()" : "null")}) returning id",
            TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, answer) "
            + $"select {id}, false, 'q' || g, 'a', 'b', 1 from generate_series(1, {questions}) g");
        return id;
    }

    internal static Task AnswerAsync(int quiz, int token, bool correct) =>
        TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) "
            + $"select {quiz}, (select min(id) from assessment.spot_quiz_questions where spot_quiz_id = {quiz}), {token}, 'a', 'a', {(correct ? 1 : 0)}");

    private static Task BulkMembersAsync(int classId, int count, int offset) =>
        TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email, firebase_uid) select 1000000 + g, 'bulk' || g || '@example.invalid', 'uid-bulk' || g "
            + $"from generate_series({offset + 1}, {offset + count}) g; "
            + "insert into membership.member_profiles (user_id, name, gender) select u.id, 'Bulk ' || u.token, '1' from identity.users u "
            + $"where u.token between {1000000 + offset + 1} and {1000000 + offset + count}; "
            + $"insert into classes.class_students (class_id, token_no) select {classId}, 1000000 + g from generate_series({offset + 1}, {offset + count}) g");
}
