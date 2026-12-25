using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.StudentMatrixTests;

namespace Tsr.Db.Tests;

/// <summary>
/// The rows behind a student's figures on the student performance report (issue 416): GET /reports/students/{token}/rows beside GET /reports/students. FIG-R1 (same rows as the figure), R6 (who may see them), R7 (plain text when the rows are out of reach).
/// </summary>
public sealed class StudentRowsTests
{
    private const int Super = 929001;
    private const int Coordinator = 929004;
    private const int Coach = 929061;
    private const int ClassAdmin = 929062;
    private const int Seven = 929081;
    private const int Twice = 929082;
    private const int Unmarked = 929083;
    private const int Inactive = 929084;
    private const string From = "2026-11-01";
    private const string To = "2026-11-30";
    private const string Report = "/reports/students?gender=1&from=" + From + "&to=" + To;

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
            + "truncate assessment.spot_quiz_responses, assessment.spot_quiz_questions, assessment.spot_quiz_submissions, assessment.spot_quizzes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade; "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (2, 'AZ', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3) "
            + "on conflict (id) do update set name = excluded.name, sort_order = excluded.sort_order");
        var super_ = await MembershipTestKit.AddMemberAsync(Super, "Mx Super", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({super_}, 1)");
    }

    /// <summary>Class 101, four students: seven present of ten; two marks in one session; no mark; enrolment status I with marks (recitation 0 on the report). One session is deleted, one not held.</summary>
    private static async Task WorldAsync()
    {
        await ClassAsync(101, "SR-G-1", 1, 1, null);
        foreach (var (token, name) in new[] { (Seven, "Sr Seven"), (Twice, "Sr Twice"), (Unmarked, "Sr Unmarked"), (Inactive, "Sr Inactive") })
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
            await EnrolAsync(101, token, token == Twice ? "2026-11-15" : "2026-01-05");
        }

        await TestDatabase.ExecuteAsync($"update classes.class_students set status = 'I' where token_no = {Inactive}");
        for (var day = 1; day <= 10; day++)
        {
            var session = await SessionAsync(101, Coach, $"2026-11-{day:00}", deleted: day == 10);
            await MarkAsync(session, Seven, day <= 7, day == 2 ? 5 : 0);
            if (day == 1)
            {
                await MarkAsync(session, Twice, true, 3);
                await MarkAsync(session, Twice, false, 4);
                await MarkAsync(session, Inactive, true, 9);
            }
        }

        await MarkAsync(await SessionAsync(101, Coach, "2026-11-30", held: false), Seven, true, 2);
        await MarkAsync(await SessionAsync(101, Coach, "2026-10-31"), Seven, true, 100);
        await MarkAsync(await SessionAsync(101, Coach, "2026-12-01"), Seven, true, 100);

        var first = await QuizAsync(101, From + " 00:00:00", 3);
        var lastMidnight = await QuizAsync(101, To + " 00:00:00", 2);
        var lastLater = await QuizAsync(101, To + " 00:00:01", 2);
        var off = await QuizAsync(101, "2026-11-10 10:00:00", 2, deactivated: true);
        var own = await QuizAsync(101, "2026-11-11 10:00:00", 2, standard: false);
        foreach (var quiz in new[] { first, lastLater, off, own })
        {
            await AnswerAsync(quiz, Seven, correct: true);
        }

        await AnswerAsync(lastMidnight, Twice, correct: false);
    }

    [Test]
    public async Task TC_FIG_R1_01_Every_students_figures_equal_the_rows_of_the_page()
    {
        await WorldAsync();

        var report = await OkAsync(Super, Report);
        var students = report["students"]!.AsArray().Select(s => s!).ToList();
        Assert.That(students.Select(s => (string?)s["token"]), Is.EquivalentTo([N(Seven), N(Twice), N(Inactive)]));

        foreach (var student in students)
        {
            var rows = await OkAsync(Super, Rows(int.Parse((string)student["token"]!, CultureInfo.InvariantCulture), (int)student["classId"]!));
            var summary = rows["summary"]!;
            var token = (string)student["token"]!;
            Assert.That((int?)summary["sessions"], Is.EqualTo((int?)student["sessions"]), token);
            Assert.That(rows["sessions"]!.AsArray(), Has.Count.EqualTo((int)student["sessions"]!), token);
            Assert.That((int?)summary["present"], Is.EqualTo(rows["sessions"]!.AsArray().Count(s => (bool)s!["present"]!)), token);
            Assert.That((int?)summary["attendance"], Is.EqualTo((int?)student["attendance"]), token);
            Assert.That((int?)summary["mcqs"], Is.EqualTo((int?)student["totalMcqs"]), token);
            Assert.That(rows["mcqs"]!.AsArray(), Has.Count.EqualTo((int)student["totalMcqs"]!), token);
            Assert.That((int?)summary["mcqAttempted"], Is.EqualTo((int?)student["mcqAttempted"]), token);
            Assert.That((int?)summary["mcqScore"], Is.EqualTo((int?)student["mcqPerformance"]), token);
            Assert.That(rows["recited"]?.AsArray().Sum(r => (int)r!["recitation"]!), Is.EqualTo((int)student["recitation"]! == 0 ? (int?)null : (int)student["recitation"]!), token);
            Assert.That((bool?)student["recitationOpens"], Is.EqualTo((int)student["recitation"]! > 0), token);
            Assert.That(rows["taught"], Is.Null, token);
        }
    }

    [Test]
    public async Task TC_FIG_R1_02_The_rows_are_the_counted_ones_newest_first()
    {
        await WorldAsync();

        var seven = await OkAsync(Super, Rows(Seven, 101));
        var twice = await OkAsync(Super, Rows(Twice, 101));

        Assert.That(
            (Head: (string?)seven["name"] + " " + (string?)seven["class"] + " " + (string?)seven["level"] + " " + (string?)seven["token"], From: (string?)seven["from"], To: (string?)seven["to"], Counted: (string?)seven["countedFrom"]),
            Is.EqualTo((Head: "Sr Seven SR-G-1 SALMAN " + N(Seven), From, To, Counted: From)));
        Assert.That(
            seven["sessions"]!.AsArray().Select(s => (string?)s!["date"]),
            Is.EqualTo(Enumerable.Range(1, 10).Reverse().Select(day => $"2026-11-{day:00}")), "the deleted session of the 10th counts, the one not held and the days outside do not");
        Assert.That((int?)seven["summary"]!["present"], Is.EqualTo(7));
        Assert.That((int?)seven["summary"]!["attendance"], Is.EqualTo(70));
        Assert.That(seven["mcqs"]!.AsArray().Select(q => (string?)q!["publishedOn"]), Is.EqualTo([To, From]), "published after 00:00 of the last day, deactivated and own MCQs are not counted");
        Assert.That(seven["mcqs"]!.AsArray().Select(q => ((bool)q!["answered"]!, (int)q["correct"]!, (int)q["questions"]!)), Is.EqualTo([(false, 0, 2), (true, 1, 3)]));
        Assert.That(
            seven["recited"]!.AsArray().Select(r => ((string?)r!["date"], (string?)r["class"], (int)r["recitation"]!)),
            Is.EqualTo([(To, "SR-G-1", 2), ("2026-11-02", "SR-G-1", 5)]), "recitation counts sessions held or not");
        Assert.That(twice["sessions"]!.AsArray(), Has.Count.EqualTo(2), "two marks in one session are two rows, as the report counts them");
        Assert.That((int?)twice["summary"]!["attendance"], Is.EqualTo(50));
    }

    [Test]
    public async Task TC_FIG_R6_01_Only_who_may_see_the_report_and_the_class_may_open_the_rows()
    {
        await WorldAsync();
        await ClassAsync(102, "SR-G-2", 1, 1, Coach, city: "Srother");
        await MembershipTestKit.AddMemberAsync(Coach, "Sr Coach", "1");
        await MembershipTestKit.AddMemberAsync(ClassAdmin, "Sr ClassAdmin", "1");
        await EnrolAsync(101, ClassAdmin, null);
        await TestDatabase.ExecuteAsync($"update classes.class_students set mcq_admin = 1 where token_no = {ClassAdmin}");
        await CoordinatorOfMxvilleAsync();

        var signedOut = await kit.SendUnsignedAsync(HttpMethod.Get, Rows(Seven, 101));
        var teacher = await kit.SendAsync(Coach, HttpMethod.Get, Rows(Seven, 101));
        var classAdmin = await kit.SendAsync(ClassAdmin, HttpMethod.Get, Rows(Seven, 101));
        var outside = await kit.SendAsync(Coordinator, HttpMethod.Get, Rows(Seven, 102));
        var notOnRoster = await kit.SendAsync(Super, HttpMethod.Get, Rows(Seven, 102));
        var nobody = await kit.SendAsync(Super, HttpMethod.Get, Rows(0, 101));
        var otherGender = await kit.SendAsync(Super, HttpMethod.Get, Rows(Seven, 101).Replace("gender=1", "gender=2", StringComparison.Ordinal));
        var inside = await kit.SendAsync(Coordinator, HttpMethod.Get, Rows(Seven, 101));

        Assert.That(signedOut.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(teacher.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(classAdmin.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        foreach (var answer in new[] { outside, notOnRoster, nobody, otherGender })
        {
            Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.NotFound, "No record of this student in this class for these dates")));
        }

        Assert.That(inside.Status, Is.EqualTo(HttpStatusCode.OK), inside.Body);
    }

    [Test]
    [TestCase("", "class_id must be a class")]
    [TestCase("class_id=0", "class_id must be a class")]
    [TestCase("class_id=101&from=2026-11-02&to=2026-11-01", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("class_id=101&from=2015-01-01&to=2026-11-01", "The range can cover at most 10 years")]
    public async Task TC_FIG_R6_02_A_bad_class_or_period_is_422(string query, string detail)
    {
        await WorldAsync();

        var answer = await kit.SendAsync(Super, HttpMethod.Get, $"/reports/students/{Seven}/rows?{query}");

        Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, detail)));
    }

    [Test]
    public async Task TC_FIG_R7_01_A_recitation_mark_out_of_reach_leaves_the_figure_plain_and_the_list_null()
    {
        await WorldAsync();
        await ClassAsync(102, "SR-G-2", 1, 1, null, city: "Srother");
        await MarkAsync(await SessionAsync(102, Coach, "2026-11-05"), Seven, true, 50);
        await CoordinatorOfMxvilleAsync();

        var theirs = (await OkAsync(Coordinator, Report))["students"]!.AsArray().Single(s => (string?)s!["token"] == N(Seven))!;
        var page = await OkAsync(Coordinator, Rows(Seven, 101));
        var wide = (await OkAsync(Super, Report))["students"]!.AsArray().Single(s => (string?)s!["token"] == N(Seven) && (int)s["classId"]! == 101)!;

        Assert.That(((int)theirs["recitation"]!, (bool)theirs["recitationOpens"]!), Is.EqualTo((57, false)));
        Assert.That(page["recited"], Is.Null);
        Assert.That(page["sessions"]!.AsArray(), Has.Count.EqualTo(10));
        Assert.That((bool)wide["recitationOpens"]!, Is.True);
    }

    [Test]
    public async Task TC_FIG_R7_03_A_recitation_mark_of_no_class_leaves_the_figure_plain_and_the_list_null()
    {
        await WorldAsync();
        var session = await SessionAsync(101, Coach, "2026-11-05");
        await MarkAsync(session, Seven, true, 50);
        await TestDatabase.ExecuteAsync($"update classes.class_sessions set class_id = null where id = {session}");

        var student = (await OkAsync(Super, Report))["students"]!.AsArray().Single(s => (string?)s!["token"] == N(Seven))!;
        var page = await OkAsync(Super, Rows(Seven, 101));

        Assert.That(((int)student["recitation"]!, (bool)student["recitationOpens"]!), Is.EqualTo((57, false)));
        Assert.That(page["recited"], Is.Null);
    }

    [Test]
    public async Task TC_FIG_R6_05_A_student_the_report_leaves_out_of_the_period_is_404_like_a_missing_one()
    {
        await WorldAsync();

        var report = await OkAsync(Super, Report);
        var unmarked = await kit.SendAsync(Super, HttpMethod.Get, Rows(Unmarked, 101));
        var quiet = await kit.SendAsync(Super, HttpMethod.Get, $"/reports/students/{Seven}/rows?class_id=101&from=2026-11-12&to=2026-11-20");

        Assert.That(report["students"]!.AsArray().Select(s => (string?)s!["token"]), Does.Not.Contain(N(Unmarked)));
        foreach (var answer in new[] { unmarked, quiet })
        {
            Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.NotFound, "No record of this student in this class for these dates")));
        }
    }

    [Test]
    public async Task TC_FIG_R7_04_A_period_without_recitation_has_no_list_as_one_out_of_reach_has_none()
    {
        await WorldAsync();

        var page = await OkAsync(Super, $"/reports/students/{Seven}/rows?class_id=101&gender=1&from=2026-11-03&to=2026-11-09");

        Assert.That(page["sessions"]!.AsArray(), Has.Count.EqualTo(7));
        Assert.That(page["recited"], Is.Null);
    }

    [Test]
    public async Task TC_FIG_R1_07_A_number_two_accounts_hold_is_shown_with_both_names()
    {
        await WorldAsync();
        await TestDatabase.ExecuteAsync(
            $"insert into identity.users (token, email, firebase_uid) values ({Seven}, 'sr.second@example.invalid', 'uid-sr-second'); "
            + "insert into membership.member_profiles (user_id, name, gender) select id, 'Sr Second', '1' from identity.users where email = 'sr.second@example.invalid'");

        var page = await OkAsync(Super, Rows(Seven, 101));

        Assert.That((string?)page["name"], Is.EqualTo("Sr Seven, Sr Second"));
        Assert.That(page["sessions"]!.AsArray(), Has.Count.EqualTo(10));
    }

    [Test]
    public async Task TC_FIG_R1_03_A_list_of_more_than_1000_rows_is_refused_not_cut()
    {
        await WorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
            + $"select 101, {Coach}, date '2026-11-20', 1, {Super} from generate_series(1, 991); "
            + $"insert into classes.class_attendance (session_id, token, present) select id, {Seven}, 1 from classes.class_sessions where conducted_on = date '2026-11-20'");

        var over = await kit.SendAsync(Super, HttpMethod.Get, Rows(Seven, 101));

        Assert.That((over.Status, over.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "There are more than 1000 rows. Choose a shorter period")));
    }

    [Test]
    public async Task TC_PERF_R1_01_A_period_of_years_counts_every_year_and_its_rows_agree()
    {
        await WorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
            + $"select 101, {Coach}, date '2022-01-03' + n, 1, {Super} from generate_series(1, 600) n; "
            + $"insert into classes.class_attendance (session_id, token, present, recitation) select id, {Seven}, 1, 1 from classes.class_sessions where conducted_on < date '2024-01-01'");
        var quiz = await QuizAsync(101, "2022-02-01 10:00:00", 1);
        await TestDatabase.ExecuteAsync(
            "insert into assessment.spot_quizzes (code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, created_by, created_at) "
            + "select code || '-' || n, mcq_code, language_id, level_id, name, class_id, restrict_to_class, published_at + n * interval '1 day', published_by, created_by, created_at "
            + $"from assessment.spot_quizzes, generate_series(1, 599) n where id = {quiz}");
        const string years = "gender=1&from=2022-01-01&to=2026-11-30";

        var student = (await OkAsync(Super, $"/reports/students?{years}"))["students"]!.AsArray().Single(s => (string?)s!["token"] == N(Seven))!;
        var page = await OkAsync(Super, $"/reports/students/{Seven}/rows?class_id=101&{years}");
        var file = await kit.DownloadAsync(Super, $"/reports/students/download?format=xlsx&{years}");

        Assert.That(((int)student["sessions"]!, (int)student["recitation"]!), Is.EqualTo((611, 707)), "600 sessions of 1 from 2022, 10 of November (recitation 5, and 2 of the one not held) and 31 October (100)");
        Assert.That(page["sessions"]!.AsArray(), Has.Count.EqualTo(611));
        Assert.That(page["recited"]!.AsArray().Sum(m => (int)m!["recitation"]!), Is.EqualTo(707));
        Assert.That((int)student["totalMcqs"]!, Is.GreaterThan(600));
        Assert.That(page["mcqs"]!.AsArray(), Has.Count.EqualTo((int)student["totalMcqs"]!));
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK), file.Text);
        using var book = file.Workbook();
        var row = book.Worksheet(1).RowsUsed().Single(r => r.Cells().Any(c => c.GetString() == N(Seven)));
        Assert.That(row.Cells().Select(c => c.GetString()), Does.Contain("707"), "the file counts the same years");
    }

    [Test]
    public async Task TC_PERF_R4_01_A_period_of_years_lists_only_students_in_reach()
    {
        await WorldAsync();
        await ClassAsync(102, "SR-G-2", 1, 1, null, city: "Srother");
        await EnrolAsync(102, Seven, "2022-01-01");
        await MarkAsync(await SessionAsync(102, Coach, "2022-02-01"), Seven, true, 0);
        await CoordinatorOfMxvilleAsync();
        const string years = "gender=1&from=2022-01-01&to=2026-11-30";

        var theirs = await OkAsync(Coordinator, $"/reports/students?{years}");
        var rows = await kit.SendAsync(Coordinator, HttpMethod.Get, $"/reports/students/{Seven}/rows?class_id=102&{years}");

        Assert.That(theirs["students"]!.AsArray().Select(s => (int)s!["classId"]!), Is.Not.Empty.And.All.EqualTo(101));
        Assert.That(rows.Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    private static async Task CoordinatorOfMxvilleAsync()
    {
        var id = await MembershipTestKit.AddMemberAsync(Coordinator, "Sr Coordinator", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({id}, 5); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'sr'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (1, 'city', false, 'Mxville')");
    }

    private static string Rows(int token, int classId) => $"/reports/students/{token}/rows?class_id={classId}&gender=1&from={From}&to={To}";

    private static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static Task MarkAsync(int session, int token, bool present, int recitation) =>
        TestDatabase.ExecuteAsync($"insert into classes.class_attendance (session_id, token, present, recitation) values ({session}, {token}, {(present ? 1 : 0)}, {recitation})");

    private async Task<JsonNode> OkAsync(int caller, string path)
    {
        var answer = await kit.SendAsync(caller, HttpMethod.Get, path);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        return answer.Json!;
    }
}
