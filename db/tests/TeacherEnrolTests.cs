using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 390 (TADD-R1 to R7, capabilities/teacher-enrol.md): a teacher of an active MIQDAD, AMMAR or BILAL class adds one student and removes one; a teacher of any other level, or of another class, is refused;
/// restore, transfer and bulk add stay with <c>students:enrol</c>; a coordinator is unchanged. Through the API as the limited role.
/// </summary>
public sealed class TeacherEnrolTests
{
    private const int Admin = 901201;
    private const int Teacher = 901202;
    private const int OtherTeacher = 901203;
    private const int Student = 901211;
    private const int Free = 901212;
    private const int Salman = 9921;
    private const int Abuzar = 9922;
    private const int Miqdad = 9923;
    private const int Ammar = 9924;
    private const int Bilal = 9925;
    private const int Future = 9926;
    private const int OthersMiqdad = 9927;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.student_transfers, classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Teacher Enrol Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Teacher Enrol Teacher", "1");
        await MembershipTestKit.AddMemberAsync(OtherTeacher, "Teacher Enrol Other", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Teacher Enrol Student", "1");
        await MembershipTestKit.AddMemberAsync(Free, "Teacher Enrol Free", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({admin}, 1)");
        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (2, 'AG', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3), (4, 'AY', 'AMMAR', 4), (5, 'B', 'BILAL', 5), (6, 'NW', 'NEWLEVEL', 6) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({Salman}, 'TE-1', 1, 'telink1', 'Te Salman', 1, {Teacher}, 1, 'Offline', 'A', {Admin}), ({Abuzar}, 'TE-2', 1, 'telink2', 'Te Abuzar', 2, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({Miqdad}, 'TE-3', 1, 'telink3', 'Te Miqdad', 3, {Teacher}, 1, 'Offline', 'A', {Admin}), ({Ammar}, 'TE-4', 1, 'telink4', 'Te Ammar', 4, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({Bilal}, 'TE-5', 1, 'telink5', 'Te Bilal', 5, {Teacher}, 1, 'Offline', 'A', {Admin}), ({Future}, 'TE-6', 1, 'telink6', 'Te Future', 6, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({OthersMiqdad}, 'TE-7', 1, 'telink7', 'Te Others', 3, {OtherTeacher}, 1, 'Offline', 'A', {Admin}); "
            + "insert into classes.class_students (class_id, token_no, joined_on, mcq_admin) select id, " + Student + ", current_date, 0 from classes.classes");
    }

    private Task<MembershipTestKit.Reply> AddAsync(int caller, int classId) =>
        kit.SendAsync(caller, HttpMethod.Post, $"/classes/{classId}/students", $$"""{"token": {{Free}}}""");

    private Task<MembershipTestKit.Reply> RemoveAsync(int caller, int classId) =>
        kit.SendAsync(caller, HttpMethod.Post, $"/classes/{classId}/students/{Student}/remove", """{"reason": "left"}""");

    private static Task<long> ActiveAsync(int classId, int token) =>
        MembershipTestKit.CountAsync("classes.class_students", $"class_id = {classId} and token_no = {token} and status = 'A' and removed_at is null");

    [TestCase(Miqdad)]
    [TestCase(Ammar)]
    [TestCase(Bilal)]
    public async Task A_teacher_adds_and_removes_a_student_of_an_open_level_class(int classId)
    {
        var added = await AddAsync(Teacher, classId);
        Assert.That(added.Status, Is.EqualTo(HttpStatusCode.OK), added.Body);
        Assert.That(await ActiveAsync(classId, Free), Is.EqualTo(1));

        var removed = await RemoveAsync(Teacher, classId);
        Assert.That(removed.Status, Is.EqualTo(HttpStatusCode.OK), removed.Body);
        Assert.That(await ActiveAsync(classId, Student), Is.EqualTo(0));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'classes.student_enrolled'"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'classes.student_removed'"), Is.EqualTo(1));
    }

    [TestCase(Salman)]
    [TestCase(Abuzar)]
    [TestCase(Future)]
    public async Task A_teacher_of_a_closed_level_class_is_refused_both_ways_and_nothing_changes(int classId)
    {
        Assert.That((await AddAsync(Teacher, classId)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await RemoveAsync(Teacher, classId)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await ActiveAsync(classId, Free), Is.EqualTo(0));
        Assert.That(await ActiveAsync(classId, Student), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.EqualTo(0));
    }

    [Test]
    public async Task A_teacher_of_another_class_is_refused_even_on_an_open_level()
    {
        Assert.That((await AddAsync(Teacher, OthersMiqdad)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await RemoveAsync(Teacher, OthersMiqdad)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await ActiveAsync(OthersMiqdad, Free), Is.EqualTo(0));
        Assert.That(await ActiveAsync(OthersMiqdad, Student), Is.EqualTo(1));
    }

    [Test]
    public async Task A_coordinator_still_changes_students_of_every_level()
    {
        Assert.That((await AddAsync(Admin, Salman)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await RemoveAsync(Admin, Salman)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await AddAsync(Admin, Miqdad)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task A_teacher_is_still_refused_restore_transfer_and_bulk_add_on_an_open_level_class()
    {
        await RemoveAsync(Admin, Miqdad);

        var restore = await kit.SendAsync(Teacher, HttpMethod.Post, $"/classes/{Miqdad}/students/{Student}/restore", "{}");
        var transfer = await kit.SendAsync(Teacher, HttpMethod.Post, $"/classes/{Miqdad}/students/{Student}/transfer", $$"""{"toClassId": {{Ammar}}}""");
        var bulk = await kit.SendAsync(Teacher, HttpMethod.Post, $"/classes/{Miqdad}/students/bulk", """{"lines": ["Invented Name"], "resolutions": {}}""");

        Assert.That(restore.Status, Is.EqualTo(HttpStatusCode.Forbidden), restore.Body);
        Assert.That(transfer.Status, Is.EqualTo(HttpStatusCode.Forbidden), transfer.Body);
        Assert.That(bulk.Status, Is.EqualTo(HttpStatusCode.Forbidden), bulk.Body);
        Assert.That(await ActiveAsync(Miqdad, Student), Is.EqualTo(0));
    }

    [TestCase(Miqdad, Teacher, true)]
    [TestCase(Salman, Teacher, false)]
    [TestCase(Salman, Admin, true)]
    public async Task The_roster_says_whether_the_caller_may_add_and_remove(int classId, int caller, bool expected)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, $"/classes/{classId}/students");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Contain($"\"canChangeStudents\":{(expected ? "true" : "false")}"));
    }

    // The limit is kept per member in memory for the life of the API, so this test has a teacher of its own.
    [Test]
    public async Task A_teacher_is_refused_the_31st_add_within_an_hour_and_a_coordinator_is_not_limited()
    {
        for (var call = 1; call <= 30; call++)
        {
            Assert.That((await AddAsync(OtherTeacher, OthersMiqdad)).Status, Is.EqualTo(HttpStatusCode.OK), $"call {call}");
        }

        var refused = await AddAsync(OtherTeacher, OthersMiqdad);
        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.TooManyRequests), refused.Body);
        Assert.That(refused.Body, Does.Contain("Too many students added. Please wait a while and try again."));

        for (var call = 1; call <= 31; call++)
        {
            Assert.That((await AddAsync(Admin, OthersMiqdad)).Status, Is.EqualTo(HttpStatusCode.OK), $"admin call {call}");
        }
    }
}
