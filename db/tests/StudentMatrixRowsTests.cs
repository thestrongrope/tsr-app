using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The rows behind a student's figures on the Student Matrix (issue 416): GET /reports/student-matrix/{token}/rows beside GET /reports/student-matrix. FIG-R1, R6, R7. A part of <see cref="StudentMatrixTests"/> for its clock and seed helpers.
/// </summary>
public sealed partial class StudentMatrixTests
{
    private const int Beta = 929022;
    private const int Gamma = 929023;
    private const int Delta = 929024;

    /// <summary>Class 101: Alpha present at 7 of 10 and teaches; beta has two marks in one session; Gamma none; Delta joined 5 days ago. A deleted session, an MCQ of today, a deactivated one and an own one.</summary>
    private static async Task RowsWorldAsync()
    {
        await ClassAsync(101, "MX-G-2", 2, 1, null);
        await ClassAsync(102, "MX-G-3", 3, 1, null);
        foreach (var (token, name, joined) in new[] { (Alpha, "Mx Alpha", Ago(400)), (Beta, "Mx beta", Ago(400)), (Gamma, "Mx Gamma", Ago(400)), (Delta, "Mx Delta", Ago(5)) })
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
            await EnrolAsync(101, token, joined);
        }

        for (var day = 1; day <= 10; day++)
        {
            var session = await SessionAsync(101, Teacher, Ago(day));
            await AttendAsync(session, Alpha, present: day <= 7);
            await AttendAsync(session, Delta, present: day == 1);
            if (day == 1)
            {
                await AttendAsync(session, Beta, present: false);
                await AttendAsync(session, Beta);
            }
        }

        await AttendAsync(await SessionAsync(101, Teacher, Ago(11), deleted: true), Alpha);
        await SessionAsync(102, Alpha, Ago(20));
        await SessionAsync(102, Alpha, Ago(21), held: false);
        await SessionAsync(102, Alpha, Ago(22), deleted: true);
        var today = await QuizAsync(101, Ago(0) + " 23:59:00", 2);
        var older = await QuizAsync(101, Ago(30) + " 10:00:00", 3);
        var off = await QuizAsync(101, Ago(3) + " 10:00:00", 2, deactivated: true);
        var own = await QuizAsync(101, Ago(4) + " 10:00:00", 2, standard: false);
        foreach (var quiz in new[] { today, off, own })
        {
            await AnswerAsync(quiz, Alpha, correct: true);
        }

        await TestDatabase.ExecuteAsync($"insert into assessment.spot_quiz_submissions (spot_quiz_id, token) values ({older}, {Alpha})");
        await AnswerAsync(today, Delta, correct: false);
    }

    [Test]
    public async Task TC_FIG_R1_04_Every_students_figures_equal_the_rows_of_the_page()
    {
        await RowsWorldAsync();

        var report = await OkAsync(Super, Screen);
        var students = report["rows"]!.AsArray().Select(r => r!).ToList();
        Assert.That(students, Has.Count.EqualTo(4));

        foreach (var student in students)
        {
            var token = (string)student["token"]!;
            var rows = await OkAsync(Super, $"{Screen}/{token}/rows?class_id={(int)student["classId"]!}&from={(string?)report["from"]}&to={(string?)report["to"]}");
            var summary = rows["summary"]!;
            Assert.That((int?)summary["attendance"], Is.EqualTo((int?)student["attendance"]), token);
            Assert.That((int?)summary["mcqAttempted"], Is.EqualTo((int?)student["mcqAttempted"]), token);
            Assert.That((int?)summary["mcqScore"], Is.EqualTo((int?)student["mcqScore"]), token);
            Assert.That((int?)summary["sessions"], Is.EqualTo(rows["sessions"]!.AsArray().Count), token);
            Assert.That((int?)summary["present"], Is.EqualTo(rows["sessions"]!.AsArray().Count(s => (bool)s!["present"]!)), token);
            Assert.That((int?)summary["mcqsAnswered"], Is.EqualTo(rows["mcqs"]!.AsArray().Count(q => (bool)q!["answered"]!)), token);
            var taught = rows["taught"]?.AsArray() ?? [];
            var conduction = taught.Count == 0 ? (int?)null : ((200 * taught.Count(t => (bool)t!["held"]!)) + taught.Count) / (2 * taught.Count);
            Assert.That(conduction, Is.EqualTo((int?)student["conduction"]), token);
            Assert.That((bool?)student["conductionOpens"], Is.EqualTo(taught.Count > 0), token);
        }
    }

    [Test]
    public async Task TC_FIG_R1_05_The_rows_are_the_counted_ones_from_the_joining_day_newest_first()
    {
        await RowsWorldAsync();

        var alpha = await OkAsync(Super, MatrixRows(Alpha, 101));
        var beta = await OkAsync(Super, MatrixRows(Beta, 101));
        var gamma = await OkAsync(Super, MatrixRows(Gamma, 101));
        var delta = await OkAsync(Super, MatrixRows(Delta, 101));
        var narrow = await OkAsync(Super, $"{MatrixRows(Alpha, 101)}&from={Ago(7)}&to={Ago(3)}");

        Assert.That(((string?)alpha["from"], (string?)alpha["to"], (string?)alpha["countedFrom"]), Is.EqualTo((Ago(365), Ago(0), Ago(365))), "the default period");
        Assert.That(alpha["sessions"]!.AsArray().Select(s => (string?)s!["date"]), Is.EqualTo(Enumerable.Range(1, 10).Select(Ago)));
        Assert.That((int?)alpha["summary"]!["present"], Is.EqualTo(7));
        Assert.That(
            alpha["mcqs"]!.AsArray().Select(q => ((string?)q!["publishedOn"], (bool)q["answered"]!, (int)q["correct"]!, (int)q["questions"]!)),
            Is.EqualTo([(Ago(0), true, 1, 2), (Ago(30), false, 0, 3)]), "an empty submission is not an answer");
        Assert.That(
            alpha["taught"]!.AsArray().Select(t => ((string?)t!["date"], (string?)t["class"], (bool)t["held"]!)),
            Is.EqualTo([(Ago(20), "MX-G-3", true), (Ago(21), "MX-G-3", false)]));
        Assert.That(alpha["recited"], Is.Null);
        Assert.That(narrow["sessions"]!.AsArray().Select(s => (string?)s!["date"]), Is.EqualTo(Enumerable.Range(3, 5).Select(Ago)), "both edge days in, the day outside each edge out");
        Assert.That(narrow["mcqs"]!.AsArray(), Is.Empty);
        Assert.That(beta["sessions"]!.AsArray(), Has.Count.EqualTo(10), "two marks in one session are one session");
        Assert.That((int?)beta["summary"]!["present"], Is.EqualTo(1));
        Assert.That(gamma["sessions"]!.AsArray().Select(s => (bool)s!["present"]!), Has.All.False);
        Assert.That(gamma["taught"], Is.Null, "none taught answers as out of reach does");
        Assert.That((string?)delta["countedFrom"], Is.EqualTo(Ago(5)));
        Assert.That(delta["sessions"]!.AsArray(), Has.Count.EqualTo(5));
        Assert.That(delta["mcqs"]!.AsArray(), Has.Count.EqualTo(1), "published before the joining day is not counted");
    }

    [Test]
    public async Task TC_FIG_R6_03_A_teacher_opens_their_own_classes_only_and_without_the_sessions_taught()
    {
        await TeacherWorldAsync();
        await SessionAsync(101, 929071, Ago(3));

        var own = await OkAsync(Coach, MatrixRows(929071, 101));
        var rows = RowsOf(await kit.SendAsync(Coach, HttpMethod.Get, Screen));
        var other = await kit.SendAsync(Coach, HttpMethod.Get, MatrixRows(929073, 103));
        var classAdmin = await kit.SendAsync(ClassAdmin, HttpMethod.Get, MatrixRows(929071, 101));
        var signedOut = await kit.SendUnsignedAsync(HttpMethod.Get, MatrixRows(929071, 101));
        var wrongClass = await kit.SendAsync(Super, HttpMethod.Get, MatrixRows(929071, 102));
        var nobody = await kit.SendAsync(Super, HttpMethod.Get, MatrixRows(0, 101));

        Assert.That(own["taught"], Is.Null);
        Assert.That(rows.Select(r => (bool)r["conductionOpens"]!), Has.All.False);
        Assert.That(classAdmin.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(signedOut.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        foreach (var answer in new[] { other, wrongClass, nobody })
        {
            Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.NotFound, "No record of this student in this class for these dates")));
        }
    }

    [Test]
    public async Task TC_MATRIX_R41_03_Own_rows_open_a_taught_student_without_the_sessions_taught_and_not_an_assigned_one()
    {
        await LeadWorldAsync();
        await SessionAsync(101, 929075, Ago(3));

        var taught = await OkAsync(Lead, MatrixRows(929075, 105) + "&students=own");
        var assigned = await kit.SendAsync(Lead, HttpMethod.Get, MatrixRows(929073, 101) + "&students=own");
        var wide = await kit.SendAsync(Lead, HttpMethod.Get, MatrixRows(929073, 101));

        Assert.That(taught["sessions"]!.AsArray(), Has.Count.EqualTo(1));
        Assert.That(taught["taught"], Is.Null);
        Assert.That((assigned.Status, assigned.Detail), Is.EqualTo((HttpStatusCode.NotFound, "No record of this student in this class for these dates")));
        Assert.That(wide.Status, Is.EqualTo(HttpStatusCode.OK), wide.Body);
    }

    [Test]
    [TestCase("", "class_id must be a class")]
    [TestCase("class_id=101&from=2026-06-02&to=2026-06-01", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("class_id=101&from=9999-12-01&to=9999-12-31", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("class_id=101&from=2025-01-01&to=2026-06-01", "The range can cover at most a year")]
    public async Task TC_FIG_R6_04_A_bad_class_or_period_of_the_matrix_rows_is_422(string query, string detail)
    {
        await RowsWorldAsync();

        var answer = await kit.SendAsync(Super, HttpMethod.Get, $"{Screen}/{Alpha}/rows?{query}");

        Assert.That((answer.Status, answer.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, detail)));
    }

    [Test]
    public async Task TC_FIG_R7_02_One_session_taught_in_a_class_out_of_reach_leaves_the_figure_plain_and_the_list_null()
    {
        await RowsWorldAsync();
        await ClassAsync(105, "MX-G-5", 2, 1, null, status: "I");
        await SessionAsync(105, Alpha, Ago(40));

        var row = RowsOf(await kit.SendAsync(Super, HttpMethod.Get, Screen)).Single(r => (string?)r["token"] == "929021");
        var page = await OkAsync(Super, MatrixRows(Alpha, 101));

        Assert.That((bool)row["conductionOpens"]!, Is.False);
        Assert.That(page["taught"], Is.Null);
        Assert.That(page["sessions"]!.AsArray(), Has.Count.EqualTo(10));
    }

    [Test]
    public async Task TC_FIG_R1_08_A_number_two_accounts_hold_is_shown_with_both_names_on_the_matrix_page()
    {
        await RowsWorldAsync();
        await TestDatabase.ExecuteAsync(
            $"insert into identity.users (token, email, firebase_uid) values ({Alpha}, 'mx.second@example.invalid', 'uid-mx-second'); "
            + "insert into membership.member_profiles (user_id, name, gender) select id, 'Mx Second', '1' from identity.users where email = 'mx.second@example.invalid'");

        var page = await OkAsync(Super, MatrixRows(Alpha, 101));

        Assert.That((string?)page["name"], Is.EqualTo("Mx Alpha, Mx Second"));
    }

    [Test]
    [TestCase(101, 929099, 991)]
    [TestCase(102, 929021, 999)]
    public async Task TC_FIG_R1_06_A_matrix_list_of_more_than_1000_rows_is_refused_not_cut(int classId, int teacher, int more)
    {
        await RowsWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
            + $"select {classId}, {teacher}, date '{Ago(2)}', 1, {Super} from generate_series(1, {more})");

        var over = await kit.SendAsync(Super, HttpMethod.Get, MatrixRows(Alpha, 101));

        Assert.That((over.Status, over.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "There are more than 1000 rows. Choose a shorter period")));
    }

    private static string MatrixRows(int token, int classId) => string.Create(CultureInfo.InvariantCulture, $"{Screen}/{token}/rows?class_id={classId}");

    private async Task<JsonNode> OkAsync(int caller, string path)
    {
        var answer = await kit.SendAsync(caller, HttpMethod.Get, path);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        return answer.Json!;
    }
}
