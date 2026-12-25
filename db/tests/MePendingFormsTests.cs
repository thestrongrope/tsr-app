using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// GET /me/pending-forms (issue 329, HOME-R5 to R13): the conduction forms a member's own classes have pending, for Home. The window is the 28 days before today (today itself is not counted);
/// every class below meets every day of the week, so each day of the window is one expected form and a new class with no record has 28 pending.
/// The records filed here are "not held, no reason", which cover their own day only, so the counts are the same on every weekday (the week rules are in <c>PendingDatesTests</c>). Dates are relative to today (UTC), so the file never goes stale.
/// </summary>
public sealed class MePendingFormsTests
{
    private const int Admin = 903501;
    private const int Teacher = 903511;
    private const int OtherTeacher = 903512;
    private const int Flagged = 903521;
    private const int Student = 903522;
    private const int Nobody = 903531;
    private const int Pupil1 = 903541;
    private const int Pupil2 = 903542;
    private const int Pupil3 = 903543;
    private const int Taught = 9801;
    private const int OthersClass = 9802;
    private const int ClosedClass = 9803;
    private const int FlaggedClass = 9804;
    private const string Today = "(now() at time zone 'utc')::date";

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate assessment.spot_quiz_responses, assessment.spot_quiz_questions, assessment.spot_quiz_submissions, assessment.spot_quizzes restart identity cascade");
        await TestDatabase.ExecuteAsync("truncate classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade");
        foreach (var (token, name) in new[] { (Admin, "Pf Admin"), (Teacher, "Pf Teacher"), (OtherTeacher, "Pf Other Teacher"), (Flagged, "Pf Flagged"), (Student, "Pf Student"), (Nobody, "Pf Nobody"), (Pupil1, "Pf Pupil One"), (Pupil2, "Pf Pupil Two"), (Pupil3, "Pf Pupil Three") })
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
        }

        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, status, created_by) values "
            + $"({Taught}, 'PF-1', 1, 'pflnk1', 'Pf One', 3, date '2020-01-06', {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({OthersClass}, 'PF-2', 1, 'pflnk2', 'Pf Two', 3, date '2020-01-06', {OtherTeacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({ClosedClass}, 'PF-3', 1, 'pflnk3', 'Pf Three', 3, date '2020-01-06', {Teacher}, 1, 'Offline', 'I', {Admin}), "
            + $"({FlaggedClass}, 'PF-4', 1, 'pflnk4', 'Pf Four', 3, date '2020-01-06', {OtherTeacher}, 1, 'Offline', 'A', {Admin}); "
            + "insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) "
            + $"select c.id, d, 18, 0, 'Asia/Kolkata', {Admin} from classes.classes c cross join generate_series(1, 7) as d; "
            + "insert into classes.class_students (class_id, token_no, joined_on, mcq_admin, status) values "
            + $"({Taught}, {Student}, date '2020-02-01', 0, 'A'), ({FlaggedClass}, {Flagged}, date '2020-02-01', 1, 'A'), ({FlaggedClass}, {Student}, date '2020-02-01', 0, 'A'), "
            + $"({Taught}, {Pupil1}, date '2020-02-01', 0, 'A'), ({Taught}, {Pupil2}, date '2020-02-01', 0, 'A'), ({FlaggedClass}, {Pupil3}, date '2020-02-01', 0, 'A')");
    }

    private static Task FileAsync(int classId, string day) =>
        TestDatabase.ExecuteAsync($"insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) select {classId}, teacher, {Today} - {day}, 0, {Admin} from classes.classes where id = {classId}");

    private async Task<System.Text.Json.Nodes.JsonArray> ItemsAsync(int caller) => await ListAsync(caller, "items");

    private async Task<System.Text.Json.Nodes.JsonArray> McqsAsync(int caller) => await ListAsync(caller, "mcqs");

    private async Task<System.Text.Json.Nodes.JsonArray> ListAsync(int caller, string list)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, "/me/pending-forms");
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json![list]!.AsArray();
    }

    private static Task<int> QuizAsync(int classId, string published, string name = "Pf Quiz", bool deactivated = false) =>
        TestDatabase.ScalarAsync<int>(
            "insert into assessment.spot_quizzes (code, language_id, level_id, name, class_id, restrict_to_class, published_at, published_by, created_by, created_at, deactivated_at) values "
            + $"('PFQ' || nextval(pg_get_serial_sequence('assessment.spot_quizzes', 'id')), 1, 2, '{name}', {classId}, 1, {published}, {Admin}, {Admin}, now(), {(deactivated ? "now()" : "null")}) returning id",
            TestDatabase.OwnerConnection);

    private static string DaysAgo(int days) => $"({Today} - {days})::timestamptz + interval '10 hours'";

    private static Task AttemptAsync(int quiz, int token) =>
        TestDatabase.ExecuteAsync($"insert into assessment.spot_quiz_submissions (spot_quiz_id, token) values ({quiz}, {token})");

    [Test]
    public async Task HOME_R5_a_teacher_sees_the_class_with_the_count_of_forms_not_filed()
    {
        await FileAsync(Taught, "3");
        await FileAsync(Taught, "4");

        var items = await ItemsAsync(Teacher);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0]!["classId"]!.GetValue<int>(), Is.EqualTo(Taught));
        Assert.That(items[0]!["code"]!.GetValue<string>(), Is.EqualTo("PF-1"));
        Assert.That(items[0]!["levelName"]!.GetValue<string>(), Is.EqualTo("MIQDAD"));
        Assert.That(items[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(26));
        Assert.That(items[0]!["dates"]!.AsArray(), Has.Count.EqualTo(26));
    }

    [Test]
    public async Task HOME_R6_a_class_admin_sees_the_class_they_attend()
    {
        var items = await ItemsAsync(Flagged);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0]!["classId"]!.GetValue<int>(), Is.EqualTo(FlaggedClass));
        Assert.That(items[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(28));
    }

    [TestCase(Student)]
    [TestCase(Nobody)]
    public async Task HOME_R9_a_member_who_neither_teaches_nor_administers_a_class_sees_nothing(int caller)
    {
        var items = await ItemsAsync(caller);

        Assert.That(items, Is.Empty);
    }

    [Test]
    public async Task HOME_R9_a_teacher_sees_only_their_own_active_classes()
    {
        var items = await ItemsAsync(Teacher);

        Assert.That(items.Select(i => i!["classId"]!.GetValue<int>()), Is.EqualTo(new[] { Taught }));
    }

    [Test]
    public async Task HOME_R8_the_window_is_the_28_days_before_today()
    {
        await FileAsync(Taught, "29");
        await FileAsync(Taught, "0");
        Assert.That((await ItemsAsync(Teacher))[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(28), "a record 29 days ago and one today are outside the window");

        await FileAsync(Taught, "28");
        Assert.That((await ItemsAsync(Teacher))[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(27), "a record 28 days ago is inside it");

        await FileAsync(Taught, "1");
        Assert.That((await ItemsAsync(Teacher))[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(26), "yesterday is the last day of it");
    }

    [Test]
    public async Task HOME_R10_nothing_pending_gives_an_empty_list()
    {
        for (var day = 1; day <= 28; day++)
        {
            await FileAsync(Taught, day.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.That(await ItemsAsync(Teacher), Is.Empty);
    }

    [Test]
    public async Task HOME_R11_a_teacher_sees_the_count_of_students_who_have_not_attempted_a_recent_mcq()
    {
        var quiz = await QuizAsync(Taught, DaysAgo(2), "Pf Wudu");
        await AttemptAsync(quiz, Student);

        var mcqs = await McqsAsync(Teacher);

        Assert.That(mcqs, Has.Count.EqualTo(1));
        Assert.That(mcqs[0]!["classId"]!.GetValue<int>(), Is.EqualTo(Taught));
        Assert.That(mcqs[0]!["code"]!.GetValue<string>(), Is.EqualTo("PF-1"));
        Assert.That(mcqs[0]!["quizId"]!.GetValue<int>(), Is.EqualTo(quiz));
        Assert.That(mcqs[0]!["name"]!.GetValue<string>(), Is.EqualTo("Pf Wudu"));
        Assert.That(mcqs[0]!["notAttempted"]!.GetValue<int>(), Is.EqualTo(2), "three current students, one attempted");
    }

    [Test]
    public async Task HOME_R11_the_newest_published_mcq_comes_first()
    {
        var older = await QuizAsync(Taught, DaysAgo(5), "Pf Older");
        var newer = await QuizAsync(Taught, DaysAgo(1), "Pf Newer");

        var mcqs = await McqsAsync(Teacher);

        Assert.That(mcqs.Select(m => m!["quizId"]!.GetValue<int>()), Is.EqualTo(new[] { newer, older }));
    }

    [Test]
    public async Task HOME_R11_a_class_admin_sees_the_mcq_of_the_class_they_attend()
    {
        var quiz = await QuizAsync(FlaggedClass, DaysAgo(1));

        var mcqs = await McqsAsync(Flagged);

        Assert.That(mcqs, Has.Count.EqualTo(1));
        Assert.That(mcqs[0]!["quizId"]!.GetValue<int>(), Is.EqualTo(quiz));
        Assert.That(mcqs[0]!["notAttempted"]!.GetValue<int>(), Is.EqualTo(3), "the class admin is a current student too: Flagged, Student and Pupil3");
    }

    [Test]
    public async Task HOME_R13_the_window_is_the_seven_utc_calendar_days_before_today_or_today()
    {
        await QuizAsync(Taught, DaysAgo(8), "Pf Eight");
        Assert.That(await McqsAsync(Teacher), Is.Empty, "published on the 8th UTC calendar day before today is outside the window");

        await QuizAsync(Taught, DaysAgo(7), "Pf Seven");
        Assert.That(await McqsAsync(Teacher), Has.Count.EqualTo(1), "published on the 7th UTC calendar day before today is inside it");
    }

    [Test]
    public async Task HOME_R13_an_mcq_published_in_the_future_or_not_published_gives_nothing()
    {
        await QuizAsync(Taught, "null", "Pf Draft");
        await QuizAsync(Taught, $"({Today} + 2)::timestamptz", "Pf Later");

        Assert.That(await McqsAsync(Teacher), Is.Empty);
    }

    [Test]
    public async Task HOME_R13_a_deactivated_mcq_gives_nothing()
    {
        await QuizAsync(Taught, DaysAgo(1), deactivated: true);

        Assert.That(await McqsAsync(Teacher), Is.Empty);
    }

    [Test]
    public async Task HOME_R13_nothing_is_shown_when_every_current_student_has_attempted()
    {
        var quiz = await QuizAsync(Taught, DaysAgo(1));
        foreach (var token in new[] { Student, Pupil1, Pupil2 })
        {
            await AttemptAsync(quiz, token);
        }

        Assert.That(await McqsAsync(Teacher), Is.Empty);
    }

    [Test]
    public async Task HOME_R13_a_removed_student_is_not_counted()
    {
        var quiz = await QuizAsync(Taught, DaysAgo(1));
        await AttemptAsync(quiz, Student);
        await AttemptAsync(quiz, Pupil1);
        await TestDatabase.ExecuteAsync($"update classes.class_students set removed_at = now() where class_id = {Taught} and token_no = {Pupil2}");

        Assert.That(await McqsAsync(Teacher), Is.Empty, "the one who has not attempted was removed");
    }

    [Test]
    public async Task HOME_R13_an_attempt_by_a_student_of_another_class_does_not_count()
    {
        var quiz = await QuizAsync(Taught, DaysAgo(1));
        await AttemptAsync(quiz, Pupil3);

        Assert.That((await McqsAsync(Teacher))[0]!["notAttempted"]!.GetValue<int>(), Is.EqualTo(3));
    }

    [TestCase(Student)]
    [TestCase(Nobody)]
    public async Task HOME_R11_a_member_who_neither_teaches_nor_administers_a_class_gets_no_mcq(int caller)
    {
        await QuizAsync(Taught, DaysAgo(1));
        await QuizAsync(FlaggedClass, DaysAgo(1));

        Assert.That(await McqsAsync(caller), Is.Empty);
    }

    [Test]
    public async Task HOME_R11_a_class_the_caller_does_not_teach_never_appears()
    {
        await QuizAsync(OthersClass, DaysAgo(1));
        await QuizAsync(ClosedClass, DaysAgo(1));

        Assert.That(await McqsAsync(Teacher), Is.Empty, "OthersClass is another teacher's; ClosedClass is inactive");
    }

    [Test]
    public async Task HOME_R11_the_forms_list_is_unchanged_beside_the_mcqs()
    {
        await QuizAsync(Taught, DaysAgo(1));

        var items = await ItemsAsync(Teacher);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(28));
    }

    [Test]
    public async Task HOME_R11_a_class_with_an_mcq_but_no_form_pending_still_lists_the_mcq()
    {
        for (var day = 1; day <= 28; day++)
        {
            await FileAsync(Taught, day.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        await QuizAsync(Taught, DaysAgo(1));

        Assert.That(await ItemsAsync(Teacher), Is.Empty);
        Assert.That(await McqsAsync(Teacher), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task HOME_R11_a_coordinator_who_neither_teaches_nor_administers_the_class_gets_no_mcq()
    {
        const int Coordinator = 903551;
        var coordinator = await MembershipTestKit.AddMemberAsync(Coordinator, "Pf Coordinator", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({coordinator}, 5); "
            + $"insert into access.user_permissions (user_id, permission) values ({coordinator}, 'mcqs:manage:all'), ({coordinator}, 'sessions:create:all')");
        await QuizAsync(Taught, DaysAgo(1));

        Assert.That(await McqsAsync(Coordinator), Is.Empty);
    }

    [Test]
    public async Task Without_a_sign_in_the_answer_is_a_401()
    {
        var reply = await kit.SendUnsignedAsync(HttpMethod.Get, "/me/pending-forms");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized), reply.Body);
    }
}
