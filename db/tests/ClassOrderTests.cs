using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// One order on every list of a member's own classes (issue 386): by level in course order, then the number at the end of the code, then the code. The ids run against that order, so a list that falls back to them fails.
/// </summary>
public sealed class ClassOrderTests
{
    private const int Admin = 904601;
    private const int Teacher = 904602;
    private const int Parent = 904603;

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
        foreach (var (token, name) in new[] { (Admin, "Co Admin"), (Teacher, "Co Teacher"), (Parent, "Co Parent") })
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
        }

        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (2, 'AG', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, status, created_by) values "
            + Taught(9861, "MK15", "3") + ", " + Taught(9862, "AG100", "2") + ", " + Taught(9863, "AG15", "2") + ", "
            + Attended(9864, "XX1", "null") + ", " + Attended(9865, "MK2", "3") + ", " + Attended(9866, "AGX", "2") + ", " + Attended(9867, "AG3", "2") + "; "
            + $"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) select c.id, d, 18, 0, 'Asia/Kolkata', {Admin} from classes.classes c cross join generate_series(1, 7) as d; "
            + $"insert into classes.class_students (class_id, token_no, joined_on, status) select id, {Teacher}, date '2020-02-01', 'A' from classes.classes where teacher = {Admin}");
    }

    private static string Taught(int id, string code, string level) => Row(id, code, level, Teacher);

    private static string Attended(int id, string code, string level) => Row(id, code, level, Admin);

    private static string Row(int id, string code, string level, int teacher) =>
        $"({id}, '{code}', 1, 'colnk{id}', 'Co {id}', {level}, date '2020-01-06', {teacher}, 1, 'Offline', 'A', {Admin})";

    private async Task<string> CodesAsync(int caller, string path, string? list, string field)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, path);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var rows = list is null ? reply.Json! : reply.Json![list]!;
        return string.Join(" ", rows.AsArray().Select(row => row![field]!.GetValue<string>()));
    }

    [Test]
    public async Task ORDER_R1_the_class_list_gives_the_taught_classes_then_the_others_each_in_the_order() =>
        Assert.That(await CodesAsync(Teacher, "/classes", null, "code"), Is.EqualTo("AG15 AG100 MK15 AGX AG3 MK2 XX1"));

    [Test]
    public async Task ORDER_R1_the_pending_forms_on_Home_come_in_the_order() =>
        Assert.That(await CodesAsync(Teacher, "/me/pending-forms", "items", "code"), Is.EqualTo("AG15 AG100 MK15"));

    [Test]
    public async Task ORDER_R1_a_childs_classes_come_in_the_order()
    {
        await TestDatabase.ExecuteAsync("insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by, created_at, activated_at) "
            + $"select {Parent}, {Teacher}, 'father', 'active', 'token_entry', id, now(), now() from identity.users where token = {Parent}");

        Assert.That(await CodesAsync(Parent, $"/me/children/{Teacher}/classes", null, "class_code"), Is.EqualTo("AGX AG3 MK2 XX1"));
    }
}
