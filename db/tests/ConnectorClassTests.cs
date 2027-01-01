using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// Classes through a member's AI app (issue 535 part six, REP-R184 to R194; the cases of the plan): a super admin finds a class with its details, proposes a change, sees the line and makes it;
/// the rules are those of the screens. On the classes of <see cref="SavedWeeklyWorld"/>.
/// </summary>
public sealed partial class ConnectorTests
{
    private async Task ClassWorldAsync()
    {
        await TeamWorldAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.outbox, classes.class_audit_log, classes.class_schedule_topics, classes.class_tags, classes.tags, classes.topics, "
            + "notifications.class_scheduled_notification_runs, notifications.class_scheduled_notifications restart identity cascade; "
            + $"insert into classes.tags (id, name, created_by) values (1, 'Evening', {Super}), (2, 'Youth', {Super}); "
            + $"insert into classes.topics (id, name, is_vocational, sort_order, created_by) values (9921, 'Tp', 0, 1, {Super}); "
            // A teacher is a member who is now a student of an active class.
            + $"insert into classes.class_students (class_id, token_no, status) values (98604, {TeacherAlif}, 'A'), (98605, {TeacherBa}, 'A'), (98608, {TeacherLady}, 'A'), (98601, {Ann}, 'A'), (98601, {Cal}, 'A')");
    }

    private static Task ClassesAsync(string set, params int[] ids) =>
        TestDatabase.ExecuteAsync($"update classes.classes set {set} where id in ({string.Join(',', ids)})");

    private async Task<List<JsonNode>> FoundClassesAsync(string arguments, int person = Super) =>
        [.. (await AnswerAsync(person, "find_classes", arguments))["classes"]!.AsArray().Select(c => c!)];

    // ---- finding ----

    [Test]
    public async Task TC_REP_R184_01_a_super_admin_sees_every_detail_and_another_reader_none_of_them()
    {
        await ClassWorldAsync();
        await ClassesAsync("address = '12 Wk Road'", 98601);
        await TestDatabase.ExecuteAsync($"insert into classes.class_tags (class_id, tag_id, created_by) values (98601, 2, {Super})");

        var details = (await FoundClassesAsync("""{"code":"WK-1"}"""))[0]["details"]!;
        var other = await CallAsync(GentsAdmin, "find_classes", """{"code":"WK-1"}""");

        Assert.That(
            details.ToJsonString(),
            Is.EqualTo($$"""{"class_id":98601,"teacher_number":{{TeacherAlif}},"start_date":"2019-01-07","language":"English","format":"offline","location":"Wk Hall","address":"12 Wk Road","tags":["Youth"],"times":[{"day":"monday","time":"18:00","timezone":"Asia/Kolkata"}]}"""));
        Assert.That(other.IsError, Is.False, other.Text);
        Assert.That(other.Text, Does.Contain("WK-1").And.Not.Contain("class_id").And.Not.Contain("details").And.Not.Contain("12 Wk Road").And.Not.Contain(TeacherAlif.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [TestCase("start_date", new[] { "WK-1" })]
    [TestCase("language", new[] { "WK-2" })]
    [TestCase("city", new[] { "WK-3", "WK-4" })]
    public async Task TC_REP_R185_01_missing_finds_the_active_classes_that_lack_it(string missing, string[] codes)
    {
        await ClassWorldAsync();
        await ClassesAsync("started_on = null", 98601, 98609);
        await ClassesAsync("language_id = null", 98602, 98609);
        await ClassesAsync("city = null", 98603, 98609);
        await ClassesAsync("city = '  '", 98604);

        var found = await FoundClassesAsync($$"""{"missing":"{{missing}}"}""");

        Assert.That(found.Select(c => (string)c["code"]!), Is.EquivalentTo(codes));
    }

    [TestCase(GentsAdmin, """{"missing":"city"}""", Refused)]
    [TestCase(Super, """{"missing":"teacher"}""", "The argument missing must be start_date, language or city")]
    [TestCase(Super, """{"missing":"city","state":"closed"}""", "missing looks at active classes: leave state and the closing dates out")]
    [TestCase(Super, """{"missing":"city","closedFrom":"2026-01-01"}""", "missing looks at active classes: leave state and the closing dates out")]
    public async Task TC_REP_R185_01_missing_is_refused_to_others_and_for_closed_classes(int person, string arguments, string refusal)
    {
        await ClassWorldAsync();

        Assert.That(await RefusalAsync(person, "find_classes", arguments), Is.EqualTo(refusal));
    }

    [Test]
    public async Task TC_REP_R193_01_two_classes_with_one_code_are_both_found_with_id_level_teacher_and_city()
    {
        await ClassWorldAsync();
        await ClassesAsync("code = 'WK-1'", 98602);

        var found = await FoundClassesAsync("""{"code":"WK-1"}""");

        Assert.That(
            found.Select(c => ((int)c["details"]!["class_id"]!, (string)c["level"]!, (string)c["teacher"]!, (string)c["city"]!)),
            Is.EquivalentTo(new[] { (98601, "MIQDAD", "Wk Teacher Alif", "Solo"), (98602, "ABUZAR", "Wk Teacher Ba", "Solo") }));
    }
}
