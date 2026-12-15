using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// GET /me/pending-forms (issue 329, HOME-R5 to R10): the conduction forms a member's own classes have pending, for Home. The window is the 15 days before today (today itself is not counted);
/// every class below meets every day of the week, so each day of the window is one expected form and a new class with no record has 15 pending. Dates are relative to today (UTC), so the file never goes stale.
/// </summary>
public sealed class MePendingFormsTests
{
    private const int Admin = 903501;
    private const int Teacher = 903511;
    private const int OtherTeacher = 903512;
    private const int Flagged = 903521;
    private const int Student = 903522;
    private const int Nobody = 903531;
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
        await TestDatabase.ExecuteAsync("truncate classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade");
        foreach (var (token, name) in new[] { (Admin, "Pf Admin"), (Teacher, "Pf Teacher"), (OtherTeacher, "Pf Other Teacher"), (Flagged, "Pf Flagged"), (Student, "Pf Student"), (Nobody, "Pf Nobody") })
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
            + $"({Taught}, {Student}, date '2020-02-01', 0, 'A'), ({FlaggedClass}, {Flagged}, date '2020-02-01', 1, 'A'), ({FlaggedClass}, {Student}, date '2020-02-01', 0, 'A')");
    }

    private static Task FileAsync(int classId, string day) =>
        TestDatabase.ExecuteAsync($"insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) select {classId}, teacher, {Today} - {day}, 1, {Admin} from classes.classes where id = {classId}");

    private async Task<System.Text.Json.Nodes.JsonArray> ItemsAsync(int caller)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, "/me/pending-forms");
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!["items"]!.AsArray();
    }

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
        Assert.That(items[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(13));
    }

    [Test]
    public async Task HOME_R6_a_class_admin_sees_the_class_they_attend()
    {
        var items = await ItemsAsync(Flagged);

        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0]!["classId"]!.GetValue<int>(), Is.EqualTo(FlaggedClass));
        Assert.That(items[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(15));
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
    public async Task HOME_R8_the_window_is_the_fifteen_days_before_today()
    {
        await FileAsync(Taught, "16");
        await FileAsync(Taught, "0");
        Assert.That((await ItemsAsync(Teacher))[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(15), "a record 16 days ago and one today are outside the window");

        await FileAsync(Taught, "15");
        Assert.That((await ItemsAsync(Teacher))[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(14), "a record 15 days ago is inside it");

        await FileAsync(Taught, "1");
        Assert.That((await ItemsAsync(Teacher))[0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(13), "yesterday is the last day of it");
    }

    [Test]
    public async Task HOME_R10_nothing_pending_gives_an_empty_list()
    {
        for (var day = 1; day <= 15; day++)
        {
            await FileAsync(Taught, day.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.That(await ItemsAsync(Teacher), Is.Empty);
    }

    [Test]
    public async Task Without_a_sign_in_the_answer_is_a_401()
    {
        var reply = await kit.SendUnsignedAsync(HttpMethod.Get, "/me/pending-forms");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized), reply.Body);
    }
}
