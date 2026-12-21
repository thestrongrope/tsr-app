using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// GET /classes/{id} for a deactivated class (issue 382, DEACT-R1 to R3): a caller holding deactivated-classes:manage reads it, read only; every other caller gets the 404 of a class that does not exist;
/// an active class answers as before; a write on the deactivated class is still refused. The list the holder opens it from applies no gender scope, so neither does this.
/// </summary>
public sealed class ClassDetailDeactivatedTests
{
    private const int Holder = 901301;
    private const int HolderLadies = 901302;
    private const int Teacher = 901303;
    private const int Student = 901304;
    private const int Coordinator = 901305;
    private const int Closed = 9931;
    private const int Open = 9932;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.class_audit_log, classes.class_schedule_topics, classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        var holder = await MembershipTestKit.AddMemberAsync(Holder, "Detail Holder", "1");
        var ladies = await MembershipTestKit.AddMemberAsync(HolderLadies, "Detail Holder Ladies", "2");
        await MembershipTestKit.AddMemberAsync(Teacher, "Detail Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Detail Student", "1");
        var coordinator = await MembershipTestKit.AddMemberAsync(Coordinator, "Detail Coordinator", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({holder}, 1), ({ladies}, 1); "
            + $"insert into access.user_permissions (user_id, permission) values ({coordinator}, 'classes:read:all'); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + $"insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({Closed}, 'DD-1', 1, 'ddlink1', 'Closed Class', 3, {Teacher}, 1, 'Offline', 'I', {Teacher}), ({Open}, 'DD-2', 1, 'ddlink2', 'Open Class', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}); "
            + $"insert into classes.class_schedules (id, class_id, day, hour, minute, timezone, created_by) values (1, {Closed}, 2, 18, 0, 'Asia/Kolkata', {Teacher}); "
            + $"update membership.member_profiles set mobile = '+910000013031' where user_id = (select id from identity.users where token = {Teacher})");
    }

    [Test]
    public async Task A_holder_reads_a_deactivated_class_read_only_whatever_its_gender()
    {
        var reply = await kit.SendAsync(Holder, HttpMethod.Get, $"/classes/{Closed}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Contain("\"status\":\"I\"").Or.Contain("\"status\": \"I\""));
        Assert.That(reply.Body, Does.Contain("DD-1").And.Contain("MIQDAD"));
        Assert.That(reply.Body, Does.Not.Contain("ddlink1"), "the join code is for the class's own teacher and managers");
        Assert.That(reply.Body, Does.Not.Contain("+910000013031"), "the list shows no phone, so neither do the details");

        var ladies = await kit.SendAsync(HolderLadies, HttpMethod.Get, $"/classes/{Closed}");
        Assert.That(ladies.Status, Is.EqualTo(HttpStatusCode.OK), "the list applies no gender scope, so neither does the details");
    }

    [Test]
    public async Task Everyone_else_gets_the_404_of_a_class_that_does_not_exist()
    {
        var missing = await kit.SendAsync(Holder, HttpMethod.Get, "/classes/9999");
        foreach (var caller in new[] { Teacher, Student, Coordinator })
        {
            var reply = await kit.SendAsync(caller, HttpMethod.Get, $"/classes/{Closed}");
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), $"caller {caller}: {reply.Body}");
            Assert.That(reply.Body, Is.EqualTo(missing.Body));
        }
    }

    [Test]
    public async Task An_active_class_answers_a_non_holder_as_before()
    {
        var reply = await kit.SendAsync(Coordinator, HttpMethod.Get, $"/classes/{Open}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [Test]
    public async Task A_holder_still_cannot_write_to_a_deactivated_class()
    {
        var reply = await kit.SendAsync(Holder, HttpMethod.Put, $"/classes/{Closed}", """{"name": "Renamed"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", $"id = {Closed} and name = 'Closed Class'"), Is.EqualTo(1));
    }

    [Test]
    public async Task An_active_class_with_a_lowercase_status_is_still_active()
    {
        await TestDatabase.ExecuteAsync($"update classes.classes set status = 'a' where id = {Open}");

        var reply = await kit.SendAsync(Coordinator, HttpMethod.Get, $"/classes/{Open}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [Test]
    public async Task A_class_with_any_other_status_answers_a_holder_with_the_404()
    {
        await TestDatabase.ExecuteAsync($"update classes.classes set status = 'X' where id = {Closed}");

        var reply = await kit.SendAsync(Holder, HttpMethod.Get, $"/classes/{Closed}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), reply.Body);
    }
}
