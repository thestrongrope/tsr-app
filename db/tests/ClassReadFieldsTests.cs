using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Two additive read fields the app needs (PHP sends neither): <c>class.extraStudents</c> on GET /classes/{id}/manage (the stored legacy text, null when null or only white space) and
/// <c>mcqAdmin</c> on each GET /classes item (true only where the caller attends and their OWN enrolment row carries the MCQ-admin flag).
/// </summary>
public sealed class ClassReadFieldsTests
{
    private const int Admin = 903201;
    private const int Teacher = 903202;
    private const int Flagged = 903203;
    private const int Plain = 903204;
    private const int WithText = 9321;
    private const int NoText = 9322;
    private const int BlankText = 9323;
    private const int FlaggedClass = 9324;
    private const int PlainClass = 9325;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Rf Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Rf Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Flagged, "Rf Flagged", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Rf Plain", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, extra_students) values "
            + $"({WithText}, 'RF-1', 1, 'rflnk1', 'Rf Text', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, E'Ali Khan, 0000011\\nSara Noor'), "
            + $"({NoText}, 'RF-2', 1, 'rflnk2', 'Rf No Text', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, null), "
            + $"({BlankText}, 'RF-3', 1, 'rflnk3', 'Rf Blank', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, E' \\n\\t '), "
            + $"({FlaggedClass}, 'RF-4', 1, 'rflnk4', 'Rf Flagged', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, null), "
            + $"({PlainClass}, 'RF-5', 1, 'rflnk5', 'Rf Plain', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, null); "
            + "insert into classes.class_students (class_id, token_no, joined_on, mcq_admin) values "
            + $"({FlaggedClass}, {Flagged}, date '2025-01-06', 1), ({FlaggedClass}, {Plain}, date '2025-01-06', 0), "
            + $"({PlainClass}, {Flagged}, date '2025-01-06', 0), ({PlainClass}, {Plain}, date '2025-01-06', 1), "
            + $"({NoText}, {Flagged}, date '2025-01-06', null)");
    }

    [Test]
    public async Task The_manage_read_carries_the_legacy_text_and_null_for_no_text_or_white_space_only()
    {
        var withText = await kit.SendAsync(Admin, HttpMethod.Get, $"/classes/{WithText}/manage");
        var noText = await kit.SendAsync(Admin, HttpMethod.Get, $"/classes/{NoText}/manage");
        var blank = await kit.SendAsync(Admin, HttpMethod.Get, $"/classes/{BlankText}/manage");

        Assert.That(withText.Status, Is.EqualTo(HttpStatusCode.OK), withText.Body);
        Assert.That(withText.Json!["class"]!["extraStudents"]?.GetValue<string>(), Is.EqualTo("Ali Khan, 0000011\nSara Noor"));
        Assert.That(noText.Json!["class"]!.AsObject().ContainsKey("extraStudents"), Is.True, "the key is present, with null");
        Assert.That(noText.Json!["class"]!["extraStudents"], Is.Null, noText.Body);
        Assert.That(blank.Json!["class"]!["extraStudents"], Is.Null, blank.Body);
    }

    [Test]
    public async Task The_manage_read_still_refuses_a_caller_without_permission_before_showing_the_text()
    {
        var reply = await kit.SendAsync(Flagged, HttpMethod.Get, $"/classes/{WithText}/manage");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Forbidden), reply.Body);
        Assert.That(reply.Body, Does.Not.Contain("Ali Khan"));
    }

    [Test]
    public async Task The_list_marks_mcqAdmin_only_on_the_attended_class_where_the_callers_own_row_has_the_flag()
    {
        var reply = await kit.SendAsync(Flagged, HttpMethod.Get, "/classes");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(McqAdminOf(reply.Json!, FlaggedClass), Is.True, "own row has the flag");
        Assert.That(McqAdminOf(reply.Json!, PlainClass), Is.False, "another student's flag in the same class does not count");
        Assert.That(McqAdminOf(reply.Json!, NoText), Is.False, "a null flag is false");
    }

    [Test]
    public async Task The_list_is_false_for_a_class_the_caller_teaches_or_only_manages()
    {
        var teacher = await kit.SendAsync(Teacher, HttpMethod.Get, "/classes");
        var admin = await kit.SendAsync(Admin, HttpMethod.Get, "/classes?include=managed");

        Assert.That(teacher.Json!.AsArray().Select(c => c!["mcqAdmin"]!.GetValue<bool>()), Has.All.False, teacher.Body);
        Assert.That(admin.Json!.AsArray(), Is.Not.Empty, admin.Body);
        Assert.That(admin.Json!.AsArray().Select(c => c!["mcqAdmin"]!.GetValue<bool>()), Has.All.False, admin.Body);
    }

    [Test]
    public async Task A_removed_enrolment_with_the_flag_does_not_mark_the_class()
    {
        await TestDatabase.ExecuteAsync($"update classes.class_students set removed_at = now() where class_id = {FlaggedClass} and token_no = {Flagged}");

        var reply = await kit.SendAsync(Flagged, HttpMethod.Get, "/classes");

        Assert.That(reply.Json!.AsArray().Any(c => c!["id"]!.GetValue<int>() == FlaggedClass), Is.False, reply.Body);
    }

    private static bool McqAdminOf(JsonNode list, int classId) =>
        list.AsArray().Single(c => c!["id"]!.GetValue<int>() == classId)!["mcqAdmin"]!.GetValue<bool>();
}
