using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// MODE (issue 385): a conducted session records "Online" or "Offline" in <c>class_sessions.session_kind</c>. A request without it records the class's format, a not-conducted session stores none,
/// a wrong value is refused, sessions recorded before the column stay NULL, and the kind comes back on the session answers and the class's format on the conduction header.
/// </summary>
public sealed class SessionKindTests
{
    private const int Admin = 904201;
    private const int Teacher = 904202;
    private const int Student = 904203;
    private const int OfflineClass = 9851;
    private const int OnlineClass = 9852;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.class_attendance, classes.class_sessions, classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Sk Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Sk Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Sk Student", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({OfflineClass}, 'SK-1', 1, 'sklnk1', 'Sk Offline', 3, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({OnlineClass}, 'SK-2', 1, 'sklnk2', 'Sk Online', 3, {Teacher}, 1, 'Online', 'A', {Admin}); "
            + $"insert into classes.class_students (class_id, token_no, joined_on) values ({OfflineClass}, {Student}, current_date), ({OnlineClass}, {Student}, current_date)");
    }

    private static string Held(string day, string? kind = null) =>
        $$"""{"conductedOn": "{{day}}", "duration": 30, "students": [{"token": {{Student}}, "present": true}], "aqaedConducted": true, "aqaedTopic": "Wudu"{{(kind is null ? string.Empty : $", \"sessionKind\": {kind}")}}}""";

    private Task<MembershipTestKit.Reply> PostAsync(int classId, string body) => kit.SendAsync(Teacher, HttpMethod.Post, $"/classes/{classId}/conduction", body);

    private static async Task<string?> StoredAsync(int classId) =>
        (await TestDatabase.RowAsync($"select session_kind from classes.class_sessions where class_id = {classId} order by id desc limit 1"))!["session_kind"];

    [Test]
    public async Task A_conducted_session_stores_the_kind_it_was_sent_and_answers_it()
    {
        var reply = await PostAsync(OfflineClass, Held("2026-03-04", "\"Online\""));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        Assert.That((string?)reply.Json!["sessionKind"], Is.EqualTo("Online"));
        Assert.That(await StoredAsync(OfflineClass), Is.EqualTo("Online"));
    }

    [Test]
    public async Task A_request_without_a_kind_records_the_class_s_format()
    {
        Assert.That((await PostAsync(OfflineClass, Held("2026-03-04"))).Status, Is.EqualTo(HttpStatusCode.Created));
        var online = await PostAsync(OnlineClass, Held("2026-03-04"));

        Assert.That(await StoredAsync(OfflineClass), Is.EqualTo("Offline"));
        Assert.That(await StoredAsync(OnlineClass), Is.EqualTo("Online"));
        Assert.That((string?)online.Json!["sessionKind"], Is.EqualTo("Online"));
    }

    [Test]
    public async Task A_session_not_conducted_stores_no_kind_whatever_was_sent()
    {
        var reply = await PostAsync(OnlineClass, """{"conductedOn": "2026-03-04", "conducted": false, "nonConductionReason": "Rain", "sessionKind": "Offline"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        Assert.That(reply.Json!["sessionKind"], Is.Null);
        Assert.That(await StoredAsync(OnlineClass), Is.Null);
    }

    [Test]
    public async Task A_wrong_kind_is_refused_and_nothing_is_written()
    {
        var reply = await PostAsync(OfflineClass, Held("2026-03-04", "\"Hybrid\""));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        Assert.That(reply.Detail, Is.EqualTo("sessionKind must be Online or Offline"));
        Assert.That(await MembershipTestKit.CountAsync("classes.class_sessions"), Is.Zero);
    }

    [Test]
    public async Task An_edit_changes_the_kind_keeps_it_when_none_is_sent_and_clears_it_when_not_conducted()
    {
        Assert.That((await PostAsync(OfflineClass, Held("2026-03-04", "\"Online\""))).Status, Is.EqualTo(HttpStatusCode.Created));
        var id = (await TestDatabase.RowAsync("select id from classes.class_sessions"))!["id"];
        var path = $"/classes/{OfflineClass}/conduction/{id}";

        var changed = await kit.SendAsync(Teacher, HttpMethod.Put, path, Held("2026-03-04", "\"Offline\""));
        Assert.That(changed.Status, Is.EqualTo(HttpStatusCode.OK), changed.Body);
        Assert.That(await StoredAsync(OfflineClass), Is.EqualTo("Offline"));

        await kit.SendAsync(Teacher, HttpMethod.Put, path, Held("2026-03-04", "\"Online\""));
        var without = await kit.SendAsync(Teacher, HttpMethod.Put, path, Held("2026-03-04"));
        Assert.That((string?)without.Json!["sessionKind"], Is.EqualTo("Online"), "no kind sent on an edit: the stored kind is kept");
        Assert.That(await StoredAsync(OfflineClass), Is.EqualTo("Online"));

        var missed = await kit.SendAsync(Teacher, HttpMethod.Put, path, """{"conductedOn": "2026-03-04", "conducted": false, "nonConductionReason": "Rain", "sessionKind": "Online"}""");
        Assert.That(missed.Status, Is.EqualTo(HttpStatusCode.OK), missed.Body);
        Assert.That(await StoredAsync(OfflineClass), Is.Null);

        var invalid = await kit.SendAsync(Teacher, HttpMethod.Put, path, Held("2026-03-04", "5"));
        Assert.That(invalid.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    [Test]
    public async Task An_edit_without_a_kind_keeps_a_session_recorded_before_the_column_as_not_recorded()
    {
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, duration, created_by) values "
            + $"({OnlineClass}, {Teacher}, date '2026-01-01', 1, 30, {Admin})");
        var id = (await TestDatabase.RowAsync("select id from classes.class_sessions"))!["id"];

        var reply = await kit.SendAsync(Teacher, HttpMethod.Put, $"/classes/{OnlineClass}/conduction/{id}", Held("2026-01-01"));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["sessionKind"], Is.Null);
        Assert.That(await StoredAsync(OnlineClass), Is.Null);
    }

    [Test]
    public async Task An_edit_without_a_kind_that_turns_a_missed_session_into_a_held_one_takes_the_class_s_format()
    {
        Assert.That((await PostAsync(OnlineClass, """{"conductedOn": "2026-03-04", "conducted": false, "nonConductionReason": "Rain"}""")).Status, Is.EqualTo(HttpStatusCode.Created));
        var id = (await TestDatabase.RowAsync("select id from classes.class_sessions"))!["id"];

        var reply = await kit.SendAsync(Teacher, HttpMethod.Put, $"/classes/{OnlineClass}/conduction/{id}", Held("2026-03-04"));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await StoredAsync(OnlineClass), Is.EqualTo("Online"));
    }

    [Test]
    public async Task The_class_format_is_read_without_regard_to_case()
    {
        await TestDatabase.ExecuteAsync($"update classes.classes set format = 'ONLINE' where id = {OfflineClass}");

        Assert.That((await PostAsync(OfflineClass, Held("2026-03-04"))).Status, Is.EqualTo(HttpStatusCode.Created));

        Assert.That(await StoredAsync(OfflineClass), Is.EqualTo("Online"));
    }

    [Test]
    public async Task A_session_recorded_before_the_column_stays_null_and_the_reads_carry_the_kind_and_the_class_format()
    {
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, duration, created_by) values "
            + $"({OnlineClass}, {Teacher}, date '2026-01-01', 1, 30, {Admin})");
        Assert.That((await PostAsync(OnlineClass, Held("2026-01-08", "\"Offline\""))).Status, Is.EqualTo(HttpStatusCode.Created));
        var oldId = (await TestDatabase.RowAsync($"select id from classes.class_sessions where conducted_on = date '2026-01-01'"))!["id"];

        var list = await kit.SendAsync(Teacher, HttpMethod.Get, $"/classes/{OnlineClass}/conduction");
        Assert.That(list.Status, Is.EqualTo(HttpStatusCode.OK), list.Body);
        var sessions = list.Json!["sessions"]!.AsArray();
        Assert.That((string?)sessions.Single(s => (string?)s!["conductedOn"] == "2026-01-01")!["sessionKind"], Is.Null);
        Assert.That((string?)sessions.Single(s => (string?)s!["conductedOn"] == "2026-01-08")!["sessionKind"], Is.EqualTo("Offline"));
        Assert.That((string?)list.Json["class"]!["format"], Is.EqualTo("Online"));

        var one = await kit.SendAsync(Teacher, HttpMethod.Get, $"/classes/{OnlineClass}/conduction/{oldId}");
        Assert.That(one.Status, Is.EqualTo(HttpStatusCode.OK), one.Body);
        Assert.That(one.Json!.AsObject().ContainsKey("session"), Is.True);
        Assert.That(one.Json["session"]!["sessionKind"], Is.Null);
        Assert.That((string?)one.Json["class"]!["format"], Is.EqualTo("Online"));

        var form = await kit.SendAsync(Teacher, HttpMethod.Get, $"/classes/{OfflineClass}/conduction/new");
        Assert.That((string?)form.Json!["class"]!["format"], Is.EqualTo("Offline"));
    }
}
