using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Syllabus hard copies (issue 400): the class's teacher asks, whoever holds the handling right for every class or for their assigned classes closes, and the teacher sees what became of it.
/// Classes 9961 (gents), 9962 (ladies), 9963 (gents, a level with no active item) and 9964 (gents, another teacher).
/// </summary>
public sealed class SyllabusCopiesTests
{
    private const string Desk = "/admin/syllabus-copies";
    private const int Teacher = 901501;
    private const int OtherTeacher = 901502;
    private const int HrAll = 901503;
    private const int HrGents = 901504;
    private const int HrIdle = 901505;
    private const int Student = 901506;
    private const int SuperAdmin = 901507;
    private const int Gents = 9961;
    private const int Ladies = 9962;
    private const int NoMaterial = 9963;
    private const int Others = 9964;
    private const int Fiqh = 9971;
    private const int Aqaid = 9972;
    private const int Inactive = 9973;
    private const int OtherLevel = 9974;
    private const int Deleted = 9975;

    private static readonly int[] TaughtClasses = [Gents, Ladies, NoMaterial];

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [TearDown]
    public Task ClearGrantsAsync() => TestDatabase.ExecuteAsync(
        "truncate access.user_permissions, access.class_access_rule_conditions, access.class_access_rules restart identity cascade; "
        + $"delete from classes.syllabus where id between {Fiqh} and {Deleted}");

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.outbox, classes.syllabus_copy_requests, classes.class_audit_log, classes.class_schedule_topics, classes.class_students, classes.class_schedules, classes.classes restart identity cascade; "
            + "truncate access.user_permissions, access.class_access_rule_conditions, access.class_access_rules restart identity cascade");
        await MembershipTestKit.AddMemberAsync(Teacher, "Hc Teacher", "1");
        await MembershipTestKit.AddMemberAsync(OtherTeacher, "Hc Other Teacher", "1");
        var hrAll = await MembershipTestKit.AddMemberAsync(HrAll, "Hc Hr All", "1");
        var hrGents = await MembershipTestKit.AddMemberAsync(HrGents, "Hc Hr Gents", "1");
        var hrIdle = await MembershipTestKit.AddMemberAsync(HrIdle, "Hc Hr Idle", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Hc Student", "1");
        var super = await MembershipTestKit.AddMemberAsync(SuperAdmin, "Hc Super", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({super}, 1); "
            + "insert into access.user_permissions (user_id, permission, granted_by, reason) values "
            + $"({hrAll}, 'syllabus-copies:manage:all', {super}, 't'), ({hrGents}, 'syllabus-copies:manage:assigned', {super}, 't'), ({hrIdle}, 'syllabus-copies:manage:assigned', {super}, 't'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {HrGents}, 1, 'all gents classes'); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3), (4, 'AM', 'AMMAR', 4) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({Gents}, 'HC-1', 1, 'hclink1', 'Hc Gents', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}), "
            + $"({Ladies}, 'HC-2', 1, 'hclink2', 'Hc Ladies', 3, {Teacher}, 2, 'Offline', 'A', {Teacher}), "
            + $"({NoMaterial}, 'HC-3', 1, 'hclink3', 'Hc No Material', 99, {Teacher}, 1, 'Offline', 'A', {Teacher}), "
            + $"({Others}, 'HC-4', 1, 'hclink4', 'Hc Others', 3, {OtherTeacher}, 1, 'Offline', 'A', {Teacher}); "
            + "insert into classes.syllabus (id, level_id, subject_name, link_type, url, sort_order, is_active, deleted_at, created_by) values "
            + $"({Fiqh}, 3, 'Hc Fiqh', 'pdf', 'https://example.invalid/f', 9001, 1, null, 1), ({Aqaid}, 3, 'Hc Aqaid', 'pdf', 'https://example.invalid/a', 9002, 1, null, 1), "
            + $"({Inactive}, 3, 'Hc Inactive', 'pdf', 'https://example.invalid/i', 9003, 0, null, 1), ({OtherLevel}, 4, 'Hc Other Level', 'pdf', 'https://example.invalid/o', 9004, 1, null, 1), "
            + $"({Deleted}, 3, 'Hc Deleted', 'pdf', 'https://example.invalid/d', 9005, 1, now(), 1); "
            + "insert into classes.class_students (class_id, token_no, joined_on, status, removed_at) values "
            + $"({Gents}, {Student}, current_date, 'A', null), ({Gents}, 901511, current_date, 'A', null), ({Gents}, 901512, current_date, 'I', now()), ({Gents}, 901513, current_date, 'A', now())");
    }

    private static string[] Of(params string[] values) => values;

    private static string RouteOf(int classId) => $"/classes/{classId}/syllabus-copies";

    private Task<MembershipTestKit.Reply> RaiseAsync(int token, int classId, int item, int copies = 5, string note = "") =>
        kit.SendAsync(token, HttpMethod.Post, RouteOf(classId), $$"""{"syllabusId": {{item}}, "copies": {{copies}}, "note": "{{note}}"}""");

    private Task<MembershipTestKit.Reply> CancelAsync(int token, int classId, int id) => kit.SendAsync(token, HttpMethod.Post, $"{RouteOf(classId)}/{id}/cancel", "{}");

    private Task<MembershipTestKit.Reply> CloseAsync(int token, int id, string status, string note = "") =>
        kit.SendAsync(token, HttpMethod.Post, $"{Desk}/{id}/close", $$"""{"status": "{{status}}", "note": "{{note}}"}""");

    private async Task<int> RaisedAsync(int classId, int item)
    {
        var reply = await RaiseAsync(Teacher, classId, item);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        return await TestDatabase.ScalarAsync<int>("select max(id) from classes.syllabus_copy_requests", TestDatabase.OwnerConnection);
    }

    private static List<JsonNode> Requests(MembershipTestKit.Reply reply) => [.. reply.Json!["requests"]!.AsArray().Select(r => r!)];

    private static List<string> Subjects(MembershipTestKit.Reply reply) => [.. Requests(reply).Select(r => (string)r["subject"]!)];

    private static Task<long> CountAsync(string where = "true") => MembershipTestKit.CountAsync("classes.syllabus_copy_requests", where);

    [Test]
    public async Task TC_SYLREQ_R1_01_a_teacher_raises_one_request_per_subject_and_both_reach_the_desk()
    {
        var first = await RaiseAsync(Teacher, Gents, Fiqh, 14, " By Friday ");
        var second = await RaiseAsync(Teacher, Gents, Aqaid);
        var desk = await kit.SendAsync(HrAll, HttpMethod.Get, Desk);

        Assert.That(first.Status, Is.EqualTo(HttpStatusCode.Created), first.Body);
        Assert.That(Subjects(second), Is.EqualTo(Of("Hc Aqaid", "Hc Fiqh")), "newest first");
        Assert.That(Subjects(desk), Is.EquivalentTo(Of("Hc Aqaid", "Hc Fiqh")));
        var row = Requests(desk).Single(r => (string)r["subject"]! == "Hc Fiqh");
        Assert.That((string)row["classCode"]!, Is.EqualTo("HC-1"));
        Assert.That((string)row["level"]!, Is.EqualTo("MIQDAD"));
        Assert.That((string)row["teacher"]!, Is.EqualTo("Hc Teacher"));
        Assert.That((int)row["copies"]!, Is.EqualTo(14));
        Assert.That((string)row["note"]!, Is.EqualTo("By Friday"));
        Assert.That((string)row["status"]!, Is.EqualTo("open"));
        Assert.That((string)row["requestedBy"]!, Is.EqualTo("Hc Teacher"));
        Assert.That(DateTimeOffset.Parse((string)row["requestedAt"]!, System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(DateTimeOffset.UtcNow).Within(TimeSpan.FromMinutes(5)));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_audit_log", $"class_id = {Gents} and action = 'updated' and performed_by = {Teacher}"), Is.EqualTo(2));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'classes.syllabus_copies_changed'"), Is.EqualTo(2));
    }

    [Test]
    public async Task TC_SYLREQ_R2_01_the_form_offers_the_active_students_and_the_active_items_of_the_level()
    {
        var form = await kit.SendAsync(Teacher, HttpMethod.Get, RouteOf(Gents));

        Assert.That(form.Status, Is.EqualTo(HttpStatusCode.OK), form.Body);
        Assert.That((int)form.Json!["defaultCopies"]!, Is.EqualTo(2));
        var items = form.Json["items"]!.AsArray().Select(i => (string)i!["subject"]!).Where(s => s.StartsWith("Hc ", StringComparison.Ordinal));
        Assert.That(items, Is.EqualTo(Of("Hc Fiqh", "Hc Aqaid")));
    }

    [TestCase(Fiqh, 0)]
    [TestCase(Fiqh, 501)]
    [TestCase(Inactive, 5)]
    [TestCase(OtherLevel, 5)]
    [TestCase(Deleted, 5)]
    [TestCase(99999, 5)]
    public async Task TC_SYLREQ_R2_02_a_bad_number_or_item_is_refused_and_nothing_is_recorded(int item, int copies)
    {
        var reply = await RaiseAsync(Teacher, Gents, item, copies);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(await CountAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_SYLREQ_R4_01_a_subject_with_an_open_request_is_refused_also_twice_at_once()
    {
        var both = await Task.WhenAll(RaiseAsync(Teacher, Gents, Fiqh), RaiseAsync(Teacher, Gents, Fiqh));
        var third = await RaiseAsync(Teacher, Gents, Fiqh);

        Assert.That(both.Select(r => r.Status), Is.EquivalentTo(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        Assert.That(third.Status, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(third.Detail, Is.EqualTo("A request for that subject is already open"));
        Assert.That(await CountAsync(), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_audit_log"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_SYLREQ_R4_02_a_closed_subject_may_be_asked_for_again()
    {
        var id = await RaisedAsync(Gents, Fiqh);
        await CloseAsync(HrAll, id, "fulfilled");

        Assert.That((await RaiseAsync(Teacher, Gents, Fiqh)).Status, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task TC_SYLREQ_R5_01_only_the_teacher_of_an_active_class_raises_reads_and_cancels()
    {
        var id = await RaisedAsync(Gents, Aqaid);
        foreach (var token in new[] { OtherTeacher, Student, HrAll, SuperAdmin })
        {
            Assert.That((await RaiseAsync(token, Gents, Fiqh)).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"raise {token}");
            Assert.That((await kit.SendAsync(token, HttpMethod.Get, RouteOf(Gents))).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"read {token}");
            Assert.That((await CancelAsync(token, Gents, id)).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"cancel {token}");
        }

        await TestDatabase.ExecuteAsync($"update classes.classes set status = 'I' where id = {Gents}");
        Assert.That((await RaiseAsync(Teacher, Gents, Fiqh)).Status, Is.EqualTo(HttpStatusCode.Forbidden), "deactivated");
        Assert.That(await CountAsync(), Is.EqualTo(1));
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, RouteOf(Gents))).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task TC_SYLREQ_R6_01_a_level_with_no_material_says_so()
    {
        var reply = await RaiseAsync(Teacher, NoMaterial, Fiqh);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(reply.Detail, Is.EqualTo("There is no syllabus material to request for this class"));
    }

    [Test]
    public async Task TC_SYLREQ_R8_01_the_app_is_told_which_classes_the_member_may_ask_for()
    {
        var teacher = await kit.SendAsync(Teacher, HttpMethod.Get, "/me/permissions");
        var student = await kit.SendAsync(Student, HttpMethod.Get, "/me/permissions");

        Assert.That(teacher.Body, Does.Contain("syllabus-copies:request:taught"));
        Assert.That(teacher.Json!["scopes"]!["taught"]!.AsArray().Select(i => (int)i!), Is.EqualTo(TaughtClasses));
        Assert.That(student.Body, Does.Not.Contain("syllabus-copies"));
    }

    [Test]
    public async Task TC_SYLREQ_R9_01_a_new_teacher_takes_the_requests_over()
    {
        var id = await RaisedAsync(Gents, Fiqh);
        await TestDatabase.ExecuteAsync($"update classes.classes set teacher = {OtherTeacher} where id = {Gents}");

        Assert.That((await kit.SendAsync(Teacher, HttpMethod.Get, RouteOf(Gents))).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await CancelAsync(Teacher, Gents, id)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(Subjects(await kit.SendAsync(OtherTeacher, HttpMethod.Get, RouteOf(Gents))), Is.EqualTo(Of("Hc Fiqh")));
        Assert.That(Subjects(await kit.SendAsync(HrAll, HttpMethod.Get, Desk)), Is.EqualTo(Of("Hc Fiqh")));
    }

    [Test]
    public async Task TC_SYLREQ_R10_01_the_teacher_cancels_an_open_request_of_their_class_only()
    {
        var id = await RaisedAsync(Gents, Fiqh);

        Assert.That((await CancelAsync(Teacher, Ladies, id)).Status, Is.EqualTo(HttpStatusCode.NotFound), "another class's request");
        var reply = await CancelAsync(Teacher, Gents, id);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var row = Requests(reply).Single();
        Assert.That((string)row["status"]!, Is.EqualTo("cancelled"));
        Assert.That((string)row["closedBy"]!, Is.EqualTo("Hc Teacher"));
        Assert.That(row["closedAt"], Is.Not.Null);
        Assert.That((await CloseAsync(HrAll, id, "fulfilled")).Status, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task TC_SYLREQ_R11_01_the_desk_shows_the_reach_open_first_and_filters_by_status()
    {
        var closed = await RaisedAsync(Gents, Fiqh);
        await CloseAsync(HrAll, closed, "declined");
        await RaisedAsync(Gents, Aqaid);
        await RaisedAsync(Ladies, Fiqh);

        var all = await kit.SendAsync(HrAll, HttpMethod.Get, Desk);
        var gents = await kit.SendAsync(HrGents, HttpMethod.Get, Desk);
        var idle = await kit.SendAsync(HrIdle, HttpMethod.Get, Desk);
        var declined = await kit.SendAsync(HrAll, HttpMethod.Get, Desk + "?status=declined");

        Assert.That(Requests(all).Select(r => (string)r["status"]!), Is.EqualTo(Of("open", "open", "declined")));
        Assert.That((bool)all.Json!["complete"]!, Is.True);
        Assert.That(Requests(gents).Select(r => (string)r["classCode"]!), Is.EqualTo(Of("HC-1", "HC-1")));
        Assert.That(idle.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Requests(idle), Is.Empty);
        Assert.That(Requests(declined), Has.Count.EqualTo(1));
        Assert.That((await kit.SendAsync(HrAll, HttpMethod.Get, Desk + "?status=lost")).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        foreach (var token in new[] { Teacher, Student, SuperAdmin })
        {
            Assert.That((await kit.SendAsync(token, HttpMethod.Get, Desk)).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{token}");
        }

        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, Desk)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase("fulfilled")]
    [TestCase("declined")]
    public async Task TC_SYLREQ_R12_01_the_teacher_sees_the_outcome_the_note_who_and_when(string status)
    {
        var id = await RaisedAsync(Gents, Fiqh);

        var closed = await CloseAsync(HrGents, id, status, "Sent with the coordinator");

        Assert.That(closed.Status, Is.EqualTo(HttpStatusCode.OK), closed.Body);
        var row = Requests(await kit.SendAsync(Teacher, HttpMethod.Get, RouteOf(Gents))).Single();
        Assert.That((string)row["status"]!, Is.EqualTo(status));
        Assert.That((string)row["closingNote"]!, Is.EqualTo("Sent with the coordinator"));
        Assert.That((string)row["closedBy"]!, Is.EqualTo("Hc Hr Gents"));
        Assert.That(row["closedAt"], Is.Not.Null);
        Assert.That(await MembershipTestKit.CountAsync("classes.class_audit_log", $"performed_by = {HrGents} and details like '%{status}%'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_SYLREQ_R13_01_the_first_outcome_is_kept_also_twice_at_once()
    {
        var id = await RaisedAsync(Gents, Fiqh);

        var both = await Task.WhenAll(CloseAsync(HrAll, id, "fulfilled"), CloseAsync(HrGents, id, "declined"));
        var first = (await TestDatabase.RowAsync("select status from classes.syllabus_copy_requests"))!["status"];
        var later = await CancelAsync(Teacher, Gents, id);

        Assert.That(both.Select(r => r.Status), Is.EquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }));
        Assert.That(later.Status, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(later.Detail, Is.EqualTo("That request is no longer open"));
        Assert.That((await TestDatabase.RowAsync("select status from classes.syllabus_copy_requests"))!["status"], Is.EqualTo(first));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_audit_log"), Is.EqualTo(2));
    }

    [Test]
    public async Task TC_SYLREQ_R14_01_a_request_outside_the_reach_cannot_be_closed()
    {
        var id = await RaisedAsync(Ladies, Fiqh);

        foreach (var token in new[] { HrGents, HrIdle, Teacher, SuperAdmin })
        {
            Assert.That((await CloseAsync(token, id, "fulfilled")).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{token}");
        }

        Assert.That(await CountAsync("status = 'open'"), Is.EqualTo(1));
        Assert.That((await CloseAsync(HrAll, 99999, "fulfilled")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task TC_SYLREQ_R15_01_the_right_is_given_by_a_named_grant_and_no_role_holds_it()
    {
        await RaisedAsync(Gents, Fiqh);
        await TestDatabase.ExecuteAsync("truncate access.user_permissions restart identity cascade");
        Assert.That((await kit.SendAsync(HrGents, HttpMethod.Get, Desk)).Status, Is.EqualTo(HttpStatusCode.Forbidden));

        var view = await kit.SendAsync(SuperAdmin, HttpMethod.Post, $"/admin/permissions/members/{HrGents}/grants", """{"permission": "syllabus-copies:manage:assigned", "reason": "HR"}""");

        Assert.That(view.Status, Is.EqualTo(HttpStatusCode.OK).Or.EqualTo(HttpStatusCode.Created), view.Body);
        Assert.That(view.Body, Does.Contain("In the classes they are assigned"));
        Assert.That(Requests(await kit.SendAsync(HrGents, HttpMethod.Get, Desk)), Has.Count.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("access.role_permissions", "permission like 'syllabus-copies:%'"), Is.Zero);
    }

    [Test]
    public async Task TC_SYLREQ_R16_01_the_handling_right_alone_opens_the_manage_tab()
    {
        var hr = await kit.SendAsync(HrGents, HttpMethod.Get, "/me/permissions");
        var teacher = await kit.SendAsync(Teacher, HttpMethod.Get, "/me/permissions");

        Assert.That((bool)hr.Json!["navigation"]!["manage"]!, Is.True);
        Assert.That((bool)teacher.Json!["navigation"]!["manage"]!, Is.False);
    }

    [Test]
    public async Task TC_SYLREQ_R17_01_an_open_request_of_a_deactivated_class_is_closed_by_a_holder_for_every_class()
    {
        var id = await RaisedAsync(Gents, Fiqh);
        await TestDatabase.ExecuteAsync($"update classes.classes set status = 'I' where id = {Gents}");

        Assert.That(Subjects(await kit.SendAsync(HrAll, HttpMethod.Get, Desk)), Is.EqualTo(Of("Hc Fiqh")));
        Assert.That(Requests(await kit.SendAsync(HrGents, HttpMethod.Get, Desk)), Is.Empty, "an assigned class is an active one");
        Assert.That((await CloseAsync(HrGents, id, "declined")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await CloseAsync(HrAll, id, "declined")).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_SYLREQ_R18_01_the_old_subject_name_stays_after_a_rename_and_a_delete()
    {
        await RaisedAsync(Gents, Fiqh);
        await TestDatabase.ExecuteAsync($"update classes.syllabus set subject_name = 'Renamed' where id = {Fiqh}");
        Assert.That(Subjects(await kit.SendAsync(HrAll, HttpMethod.Get, Desk)), Is.EqualTo(Of("Hc Fiqh")));

        await TestDatabase.ExecuteAsync($"delete from classes.syllabus where id = {Fiqh}");
        Assert.That(Subjects(await kit.SendAsync(Teacher, HttpMethod.Get, RouteOf(Gents))), Is.EqualTo(Of("Hc Fiqh")));
    }
}
