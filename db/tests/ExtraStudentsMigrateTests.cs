using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// POST /classes/{id}/extra-students/migrate (PHP ClassesModel::migrateExtraStudents): the legacy free text becomes members (placeholder address, the class's gender, mobile), enrolled in the class, and the attendance
/// recorded under each name's position moves to the new member; the text is cleared; all in one transaction. A second call finds no text; a caller without classes:update changes nothing.
/// </summary>
public sealed class ExtraStudentsMigrateTests
{
    private const int Admin = 901601;
    private const int Teacher = 901602;
    private const int Plain = 901603;
    private const int Enrolled = 901611;
    private const int ClassId = 9951;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.class_attendance, classes.class_sessions, classes.class_students, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Migrate Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Migrate Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Migrate Plain", "1");
        await MembershipTestKit.AddMemberAsync(Enrolled, "Migrate Enrolled", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({admin}, 1)");
        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + $"insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, extra_students) values ({ClassId}, 'EM-1', 1, 'emlnk1', 'Migrate Class', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, E'Ali Khan, 0000011\\n\\nSara Noor\\n'); "
            + $"insert into classes.class_students (class_id, token_no, joined_on) values ({ClassId}, {Enrolled}, current_date); "
            + $"insert into classes.class_sessions (id, class_id, teacher, conducted_on, conducted, created_by) values (1, {ClassId}, {Teacher}, '2025-09-06', 1, {Teacher}), (2, {ClassId}, {Teacher}, '2025-09-13', 1, {Teacher}); "
            + "insert into classes.class_attendance (session_id, token, name, extra_student, present) values "
            + $"(1, {Enrolled}, null, 0, 1), (1, 1, 'Ali Khan', 1, 1), (1, 2, 'Sara Noor', 1, 0), (2, 1, 'Ali Khan', 1, 0), (2, 2, 'Sara Noor', 1, 1)");
    }

    private Task<MembershipTestKit.Reply> MigrateAsync(int caller, string id = "9951") => kit.SendAsync(caller, HttpMethod.Post, $"/classes/{id}/extra-students/migrate", "{}");

    private static Task<long> EventsAsync(string type) => MembershipTestKit.CountAsync("platform.outbox", $"event_type = '{type}'");

    [Test]
    public async Task A_manager_turns_the_names_into_enrolled_members_and_moves_their_attendance()
    {
        var reply = await MigrateAsync(Admin);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Contain("\"success\":true").And.Contain("Successfully migrated 2 student(s) with 4 attendance records"));
        Assert.That(await MembershipTestKit.CountAsync("identity.users", $"email = token || '@thestrongrope.com' and firebase_uid is null and token > {Enrolled}"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("membership.member_profiles", "name = 'Ali Khan' and gender = '1' and mobile = '0000011'"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("membership.member_profiles", "name = 'Sara Noor' and gender = '1' and mobile = ''"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_students", $"class_id = {ClassId} and status = 'A' and removed_at is null and added_by is null"), Is.EqualTo(3));
        Assert.That(await MembershipTestKit.CountAsync("membership.class_registrations", $"status = 'Accepted' and for_classid = {ClassId} and token > {Enrolled}"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_attendance", "extra_student = 1"), Is.EqualTo(0));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_attendance", "extra_student = 0 and name = 'Ali Khan' and token > " + Enrolled), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_attendance", "extra_student = 0 and name = 'Sara Noor' and token > " + Enrolled + " and token <> (select token from classes.class_attendance where name = 'Ali Khan' limit 1)"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", $"id = {ClassId} and extra_students is null"), Is.EqualTo(1));
        Assert.That(await EventsAsync("classes.student_enrolled"), Is.EqualTo(2));
        Assert.That(await EventsAsync("classes.extra_students_migrated"), Is.EqualTo(1));
        Assert.That(await EventsAsync("identity.member_created"), Is.EqualTo(2));
    }

    [Test]
    public async Task A_second_call_finds_no_text_and_changes_nothing()
    {
        await MigrateAsync(Admin);
        var before = await MembershipTestKit.CountAsync("identity.users");

        var reply = await MigrateAsync(Admin);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Contain("\"success\":false").And.Contain("No students migrated: No extra students to migrate"));
        Assert.That(await MembershipTestKit.CountAsync("identity.users"), Is.EqualTo(before));
        Assert.That(await EventsAsync("classes.extra_students_migrated"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_caller_without_permission_is_refused_and_nothing_changes()
    {
        var reply = await MigrateAsync(Plain);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Forbidden), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", $"id = {ClassId} and extra_students is not null"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_attendance", "extra_student = 1"), Is.EqualTo(4));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_students"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_class_with_no_text_answers_that_there_is_nothing_to_migrate()
    {
        await TestDatabase.ExecuteAsync($"update classes.classes set extra_students = null where id = {ClassId}");

        var reply = await MigrateAsync(Admin);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Contain("No students migrated: No extra students to migrate"));
        Assert.That(await EventsAsync("classes.extra_students_migrated"), Is.EqualTo(0));
    }

    [Test]
    public async Task A_class_that_does_not_exist_is_a_404()
    {
        var reply = await MigrateAsync(Admin, "9999");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), reply.Body);
    }

    [Test]
    public async Task A_failure_part_way_leaves_everything_as_it_was()
    {
        await TestDatabase.ExecuteAsync($"update classes.classes set extra_students = E'Fine Name\\n{new string('x', 250)}' where id = {ClassId}");

        var reply = await MigrateAsync(Admin);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
        Assert.That(reply.Body, Does.Contain("Nothing was migrated. Please try again."));
        Assert.That(await MembershipTestKit.CountAsync("identity.users", $"token > {Enrolled}"), Is.EqualTo(0));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_attendance", "extra_student = 1"), Is.EqualTo(4));
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", $"id = {ClassId} and extra_students is not null"), Is.EqualTo(1));
    }

    [Test]
    public async Task Two_calls_at_once_migrate_once()
    {
        var replies = await Task.WhenAll(MigrateAsync(Admin), MigrateAsync(Admin));

        Assert.That(replies.Count(r => r.Body.Contains("\"success\":true")), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("identity.users", $"token > {Enrolled}"), Is.EqualTo(2));
    }
}
