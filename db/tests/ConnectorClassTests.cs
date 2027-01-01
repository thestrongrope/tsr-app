using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Classes.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Identity.Api;
using Tsr.Shared.Api;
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
            + $"insert into classes.tags (id, name, created_by) values (9901, 'Evening', {Super}), (9902, 'Youth', {Super}); "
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
        await TestDatabase.ExecuteAsync($"insert into classes.class_tags (class_id, tag_id, created_by) values (98601, 9902, {Super})");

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

    // ---- the tools ----

    private static readonly string[] ClassToolNames = ["propose_class_changes", "make_class_change"];

    private const string Wk1 = "class WK-1 (MIQDAD, Wk Teacher Alif (929111))";
    private const string Monday = "Monday 18:00 Asia/Kolkata";
    private const string SaturdayTime = """{"day":"saturday","time":"19:30","timezone":"Asia/Kolkata"}""";
    private const string MondayTime = """{"day":"monday","time":"18:00","timezone":"Asia/Kolkata"}""";

    private Task<JsonNode> ProposedClassAsync(string action, params string[] changes) => AnswerAsync(Super, "propose_class_changes", ChangesOf(action, changes));

    private Task<string> ClassRefusalAsync(string action, params string[] changes) => RefusalAsync(Super, "propose_class_changes", ChangesOf(action, changes));

    private async Task<JsonNode> ClassMadeAsync(JsonNode proposal) => await AnswerAsync(Super, "make_class_change", Confirmed(proposal));

    private async Task<List<string>> ClassDoneAsync(string action, params string[] changes)
    {
        var proposal = await ProposedClassAsync(action, changes);
        var made = await ClassMadeAsync(proposal);
        Assert.That((bool)made["made"]!, Is.True, made.ToJsonString());
        return Lines(proposal);
    }

    private static string Of(int id, string more = "") => $$"""{"class_id":{{id}}{{(more.Length == 0 ? "" : "," + more)}}}""";

    private static string Opening(string location = "New Hall", string more = "") =>
        $$"""{"gender":1,"level":"MIQDAD","location":"{{location}}","city":"Solo","country":"India","teacher":{{TeacherBa}},"times":[{{SaturdayTime}}]{{(more.Length == 0 ? "" : "," + more)}}}""";

    private static string Closing(int id) => Of(id, """
        "type":"completed","date":"2026-12-15","reason":"Too few students"
        """);

    private static string OpeningBody(string location = "New Hall") =>
        $$"""{"gender":1,"levelId":3,"location":"{{location}}","city":"Solo","country":"India","teacher":{{TeacherBa}},"tags":[9901],"schedules":[{"day":6,"hour":19,"minute":30,"timezone":"Asia/Kolkata"}]}""";

    private static async Task<string> SqlAsync(string sql) => await TestDatabase.ScalarAsync<string>(sql, TestDatabase.OwnerConnection) ?? string.Empty;

    private static Task<string> ClassesWrittenAsync() => SqlAsync(
        "select concat_ws('|', (select json_agg(c order by c.id) from classes.classes c), (select json_agg(t order by t.class_id, t.tag_id) from classes.class_tags t), "
        + "(select json_agg(s order by s.id) from classes.class_schedules s), (select json_agg(t order by t.id) from classes.class_schedule_topics t), "
        + "(select json_agg(s order by s.id) from classes.class_students s), (select count(*) from classes.class_audit_log), (select count(*) from platform.outbox))");

    // One class with its tags and slots, without what no two classes share.
    private static Task<string> OpenedAsync(string location) => SqlAsync(
        "select concat_ws('|', to_jsonb(c) - array['id', 'code', 'name', 'link', 'created_at', 'started_on', 'language_id', 'format', 'address'], "
        + "(select json_agg(json_build_array(t.tag_id, t.created_by, t.deleted_at) order by t.tag_id) from classes.class_tags t where t.class_id = c.id), "
        + "(select json_agg(json_build_array(s.day, s.hour, s.minute, s.timezone, s.created_by, s.deleted_at) order by s.id) from classes.class_schedules s where s.class_id = c.id), "
        + "(select json_agg(json_build_array(e.event_type, e.payload::jsonb - 'classId')) from platform.outbox e)) "
        + $"from classes.classes c where c.location = '{location}'");

    private static Task<string> OptionalAsync(string location) => SqlAsync(
        $"select concat_ws('|', coalesce(started_on::text, '-'), coalesce(language_id::text, '-'), format::text, coalesce(address::text, '-')) from classes.classes where location = '{location}'");

    // ---- opening ----

    [Test]
    public async Task TC_REP_R186_01_an_opened_class_is_what_the_route_writes_with_the_optional_details()
    {
        await ClassWorldAsync();
        var screen = await kit.SendAsync(Super, HttpMethod.Post, "/classes", OpeningBody());
        Assert.That(screen.Status, Is.EqualTo(HttpStatusCode.Created), screen.Body);
        var byScreen = (Rows: await OpenedAsync("New Hall"), Optional: await OptionalAsync("New Hall"));
        await TestDatabase.ExecuteAsync(
            "delete from classes.class_tags; delete from classes.class_schedules where class_id < 98000; delete from classes.classes where location = 'New Hall'; truncate platform.outbox");
        var before = await ClassesWrittenAsync();
        var values = Opening(more: """
            "start_date":"2026-12-20","language":"Urdu","format":"online","address":"4 New Road","tags":["Evening"]
            """);

        var proposal = await ProposedClassAsync("open_class", values);

        Assert.That(
            Lines(proposal),
            Is.EqualTo((string[])[$"Open class MK7: gents, MIQDAD, teacher Wk Teacher Ba (929112), location \"New Hall\", city \"Solo\", country \"India\", times Saturday 19:30 Asia/Kolkata. Start date 2026-12-20. Language Urdu. Online. Address \"4 New Road\". Tags Evening."]).AsCollection);
        Assert.That(((string)proposal["confirm"]!, (string)proposal["notice"]!), Is.EqualTo(("Open class MK7 (MIQDAD, Wk Teacher Ba (929112)).", NoNotice)));
        Assert.That(await ClassesWrittenAsync(), Is.EqualTo(before));

        var made = await ClassMadeAsync(proposal);

        Assert.That((bool)made["made"]!, Is.True, made.ToJsonString());
        Assert.That(await OpenedAsync("New Hall"), Is.EqualTo(byScreen.Rows));
        Assert.That((byScreen.Optional, await OptionalAsync("New Hall")), Is.EqualTo(("-|-|Offline|-", "2026-12-20|2|Online|4 New Road")));
    }

    [Test]
    public async Task TC_REP_R186_01_what_is_not_given_is_said_and_keeps_the_columns_default()
    {
        await ClassWorldAsync();

        var lines = await ClassDoneAsync("open_class", Opening());

        Assert.That(lines[0], Does.EndWith("times Saturday 19:30 Asia/Kolkata. No start date. No language. Offline. No address. No tags."));
        Assert.That(await OptionalAsync("New Hall"), Is.EqualTo("-|-|Offline|-"));
    }

    [Test]
    public async Task TC_REP_R186_02_two_classes_of_one_level_get_codes_that_follow_and_one_opened_meanwhile_gives_a_new_code()
    {
        await ClassWorldAsync();

        var both = await ProposedClassAsync("open_class", Opening("One"), Opening("Two"));

        Assert.That(Lines(both).Select(l => l.Split(':')[0]), Is.EqualTo((string[])["Open class MK7", "Open class MK8"]).AsCollection);
        var screen = await kit.SendAsync(Super, HttpMethod.Post, "/classes", OpeningBody("Screen Hall"));
        Assert.That(screen.Status, Is.EqualTo(HttpStatusCode.Created), screen.Body);

        var fresh = await ClassMadeAsync(both);

        Assert.That((bool)fresh["made"]!, Is.False);
        Assert.That((string)fresh["why"]!, Is.EqualTo("The classes have changed or the proposal is older than ten minutes: nothing was made."));
        Assert.That(Lines(fresh).Select(l => l.Split(':')[0]), Is.EqualTo((string[])["Open class MK8", "Open class MK9"]).AsCollection);
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", "location in ('One', 'Two')"), Is.Zero);
        Assert.That((bool)(await ClassMadeAsync(fresh))["made"]!, Is.True);
        Assert.That(await SqlAsync("select string_agg(code::text, ',' order by code) from classes.classes where location in ('One', 'Two')"), Is.EqualTo("MK8,MK9"));
    }

    [Test]
    public async Task TC_REP_R173_03_the_same_class_twice_within_a_minute_is_refused()
    {
        await ClassWorldAsync();
        Assert.That(await ClassRefusalAsync("open_class", Opening(), Opening("new hall")), Is.EqualTo("Change 2 of 2: This class was just created"));
        var proposal = await ProposedClassAsync("open_class", Opening());
        Assert.That(await ScreenOnHostAsync("/classes", OpeningBody()), Is.EqualTo(HttpStatusCode.Created));
        var fresh = await ClassMadeAsync(proposal);
        var before = await ClassesWrittenAsync();

        var refused = await RefusalAsync(Super, "make_class_change", Confirmed(fresh));

        Assert.That(refused, Is.EqualTo("This class was just created"));
        Assert.That(await ClassesWrittenAsync(), Is.EqualTo(before));
        Assert.That(await ProposalsAsync("made_at is null and replaced_at is null"), Is.EqualTo(1));
    }

    // ---- correcting ----

    // 98601 with a tag, a slot with a topic, and a location a screen would trim.
    private async Task DetailedAsync()
    {
        await ClassWorldAsync();
        await ClassesAsync("location = 'Wk Hall ', address = '12 Wk Road'", 98601);
        await TestDatabase.ExecuteAsync(
            $"insert into classes.class_tags (class_id, tag_id, created_by) values (98601, 9901, {Super}); "
            + $"insert into classes.class_schedule_topics (class_schedule_id, topic_id, created_by) select id, 9921, {Super} from classes.class_schedules where class_id = 98601");
    }

    private static Task<string> DetailsAsync(params string[] without) => SqlAsync(
        $"select concat_ws('|', to_jsonb(c) - array['updated_by', {string.Join(", ", without.Select(w => $"'{w}'"))}]::text[], "
        + (without.Contains("tags") ? "'', " : "(select json_agg(json_build_array(t.tag_id, t.deleted_at) order by t.tag_id) from classes.class_tags t where t.class_id = c.id), ")
        + "(select json_agg(s order by s.id) from classes.class_schedules s where s.class_id = c.id), (select json_agg(t order by t.id) from classes.class_schedule_topics t)) "
        + "from classes.classes c where c.id = 98601");

    private static Task<string> ColumnAsync(string column) => column == "tags"
        ? SqlAsync("select coalesce(string_agg(t.name::text, ',' order by t.name), '-') from classes.class_tags c join classes.tags t on t.id = c.tag_id where c.class_id = 98601 and c.deleted_at is null")
        : SqlAsync($"select coalesce({column}::text, '-') from classes.classes where id = 98601");

    [TestCase("\"teacher\":929112", "teacher", "929112")]
    [TestCase("\"start_date\":\"2026-01-05\"", "started_on", "2026-01-05")]
    [TestCase("\"start_date\":null", "started_on", "-")]
    [TestCase("\"language\":\"Urdu\"", "language_id", "2")]
    [TestCase("\"language\":null", "language_id", "-")]
    [TestCase("\"format\":\"online\"", "format", "Online")]
    [TestCase("\"location\":\"Other Hall\"", "location", "Other Hall")]
    [TestCase("\"address\":null", "address", "-")]
    [TestCase("\"city\":\"Elsewhere\"", "city", "Elsewhere")]
    [TestCase("\"country\":\"Nepal\"", "country", "Nepal")]
    [TestCase("\"tags\":[\"Youth\"]", "tags", "Youth")]
    [TestCase("\"tags\":null", "tags", "-")]
    public async Task TC_REP_R187_01_only_the_named_detail_changes(string named, string column, string value)
    {
        await DetailedAsync();
        var before = await DetailsAsync(column);

        await ClassDoneAsync("change_class", Of(98601, named));

        Assert.That(await ColumnAsync(column), Is.EqualTo(value));
        Assert.That(await DetailsAsync(column), Is.EqualTo(before));
        Assert.That(await SqlAsync("select string_agg(event_type::text, ',') from platform.outbox"), Is.EqualTo("classes.class_updated"));
    }

    [Test]
    public async Task TC_REP_R187_01_the_line_says_old_and_new_and_what_would_change_nothing_is_refused()
    {
        await DetailedAsync();

        var proposal = await ProposedClassAsync("change_class", Of(98601, "\"start_date\":null,\"language\":\"Urdu\",\"tags\":[\"Youth\",\"Evening\"]"));

        Assert.That(
            Lines(proposal),
            Is.EqualTo((string[])[$"Change {Wk1}: start date from 2019-01-07 to none; language from English to Urdu; tags from Evening to Evening, Youth."]).AsCollection);
        Assert.That((string)proposal["confirm"]!, Is.EqualTo($"Change {Wk1}: start date to none; language to Urdu; tags to Evening, Youth."));
        foreach (var same in (string[])["\"language\":\"English\"", "\"location\":\"Wk Hall\",\"tags\":[\"Evening\"]"])
        {
            Assert.That(await ClassRefusalAsync("change_class", Of(98602 - 1, same.Replace("\"location\":\"Wk Hall\"", "\"city\":\"Solo\"", StringComparison.Ordinal))), Is.EqualTo("Nothing would change in class WK-1"), same);
        }

        Assert.That(await ClassRefusalAsync("change_class", Of(98601)), Is.EqualTo("Nothing would change in class WK-1"));
    }

    [TestCase("\"language\":\"Latin\"", "Unknown language: Latin. There are: English, Urdu, Gujarati")]
    [TestCase("\"tags\":[\"Nights\"]", "Unknown tag: Nights. There are: Evening, Youth")]
    [TestCase("\"level\":\"SALMAN\"", "Unknown field: level")]
    public async Task TC_REP_R187_01_an_unknown_value_is_refused_by_name(string named, string refusal)
    {
        await ClassWorldAsync();

        Assert.That(await ClassRefusalAsync("change_class", Of(98601, named)), Is.EqualTo(refusal));
    }

    [Test]
    public async Task TC_REP_R187_01_an_unknown_level_and_weekday_are_refused_with_those_there_are()
    {
        await ClassWorldAsync();

        Assert.That(
            await ClassRefusalAsync("open_class", Opening().Replace("MIQDAD", "NOAH", StringComparison.Ordinal)), Does.StartWith("Unknown level: NOAH. There are: SALMAN, ABUZAR, MIQDAD, BILAL"));
        Assert.That(
            await ClassRefusalAsync("add_class_time", Of(98601, "\"time\":" + SaturdayTime.Replace("saturday", "funday", StringComparison.Ordinal))),
            Is.EqualTo("Unknown weekday: funday. There are: monday, tuesday, wednesday, thursday, friday, saturday, sunday"));
        Assert.That(
            await ClassRefusalAsync("add_class_time", Of(98601, "\"time\":" + SaturdayTime.Replace("Asia/Kolkata", "Mars/Base", StringComparison.Ordinal))),
            Does.StartWith("timezone is not one of the supported timezones. There are: ").And.Contain("Asia/Kolkata"));
    }

    // ---- days and times ----

    private async Task<(int Monday, int Wednesday)> TwoSlotsAsync()
    {
        await DetailedAsync();
        await TestDatabase.ExecuteAsync($"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) values (98601, 3, 7, 0, 'Asia/Kolkata', {Super})");
        var ids = (await SqlAsync("select string_agg(id::text, ',' order by id) from classes.class_schedules where class_id = 98601")).Split(',');
        return (int.Parse(ids[0], CultureInfo.InvariantCulture), int.Parse(ids[1], CultureInfo.InvariantCulture));
    }

    // The live slots as "id day hour:minute", and the ids of the slots with a live topic.
    private static Task<string> SlotsAsync() => SqlAsync(
        "select concat_ws('|', (select string_agg(concat(id, ' ', day, ' ', hour, ':', minute), ',' order by id) from classes.class_schedules where class_id = 98601 and deleted_at is null), "
        + "(select coalesce(string_agg(class_schedule_id::text, ','), '-') from classes.class_schedule_topics where deleted_at is null))");

    private const string Both = "Monday 18:00 Asia/Kolkata, Wednesday 07:00 Asia/Kolkata";

    private static string Times(string from, string to, string more = "") => $"Change the times of {Wk1} from {from} to {to}.{more}";

    [Test]
    public async Task TC_REP_R188_01_a_moved_time_keeps_its_slot_and_topics()
    {
        var (monday, wednesday) = await TwoSlotsAsync();

        var lines = await ClassDoneAsync("move_class_time", Of(98601, $"\"from\":{MondayTime},\"to\":{SaturdayTime}"));

        Assert.That(lines, Is.EqualTo((string[])[Times(Both, "Wednesday 07:00 Asia/Kolkata, Saturday 19:30 Asia/Kolkata")]).AsCollection);
        Assert.That(await SlotsAsync(), Is.EqualTo($"{monday} 6 19:30,{wednesday} 3 7:0|{monday}"));
        Assert.That(await SqlAsync("select string_agg(event_type::text, ',') from platform.outbox"), Is.EqualTo("classes.schedule_replaced"));
    }

    [Test]
    public async Task TC_REP_R188_01_an_added_time_is_one_more_slot()
    {
        var (monday, _) = await TwoSlotsAsync();

        var lines = await ClassDoneAsync("add_class_time", Of(98601, "\"time\":" + SaturdayTime));

        Assert.That(lines, Is.EqualTo((string[])[Times(Both, Both + ", Saturday 19:30 Asia/Kolkata")]).AsCollection);
        Assert.That(await SlotsAsync(), Does.Contain(" 6 19:30|").And.EndsWith("|" + monday.ToString(CultureInfo.InvariantCulture)));
    }

    [Test]
    public async Task TC_REP_R188_01_a_removed_time_goes_with_its_topics()
    {
        var (_, wednesday) = await TwoSlotsAsync();

        var lines = await ClassDoneAsync("remove_class_time", Of(98601, "\"time\":" + MondayTime));

        Assert.That(lines, Is.EqualTo((string[])[Times(Both, "Wednesday 07:00 Asia/Kolkata", " Its topics go with it.")]).AsCollection);
        Assert.That(await SlotsAsync(), Is.EqualTo($"{wednesday} 3 7:0|-"));
    }

    [Test]
    public async Task TC_REP_R188_01_a_new_week_keeps_the_slots_of_the_times_in_both()
    {
        var (_, wednesday) = await TwoSlotsAsync();

        var lines = await ClassDoneAsync(
            "set_class_week", Of(98601, $$"""
                "times":[{"day":"wednesday","time":"07:00","timezone":"Asia/Kolkata"},{{SaturdayTime}}]
                """));

        Assert.That(lines, Is.EqualTo((string[])[Times(Both, "Wednesday 07:00 Asia/Kolkata, Saturday 19:30 Asia/Kolkata", " Its topics go with it.")]).AsCollection);
        Assert.That(await SlotsAsync(), Does.StartWith($"{wednesday} 3 7:0,").And.EndsWith(" 6 19:30|-"));
    }

    [Test]
    public async Task TC_REP_R188_01_a_time_that_is_not_there_or_is_there_twice_or_changes_nothing_is_refused()
    {
        await TwoSlotsAsync();
        var move = $"\"from\":{MondayTime},\"to\":{MondayTime}";

        Assert.That(await ClassRefusalAsync("remove_class_time", Of(98601, "\"time\":" + SaturdayTime)), Is.EqualTo("Class WK-1 has no time Saturday 19:30 Asia/Kolkata"));
        Assert.That(await ClassRefusalAsync("move_class_time", Of(98601, move)), Is.EqualTo("Nothing would change in class WK-1"));
        await TestDatabase.ExecuteAsync($"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) values (98601, 1, 18, 0, 'Asia/Kolkata', {Super})");
        var twice = $"Class WK-1 has more than one time {Monday}: change its times on the screen";
        Assert.That(await ClassRefusalAsync("remove_class_time", Of(98601, "\"time\":" + MondayTime)), Is.EqualTo(twice));
        Assert.That(await ClassRefusalAsync("move_class_time", Of(98601, $"\"from\":{MondayTime},\"to\":{SaturdayTime}")), Is.EqualTo(twice));
        Assert.That(await ClassRefusalAsync("set_class_week", Of(98601, $"\"times\":[{MondayTime}]")), Is.EqualTo(twice));
    }

    // ---- reminders ----

    private static Task ReminderAsync(string status = "active", string kind = "REMINDER") => TestDatabase.ExecuteAsync(
        "insert into notifications.class_scheduled_notifications (class_id, class_schedule_id, kind, title, body, tz, status, created_by, created_by_user_id, offset_minutes) "
        + $"select 98601, s.id, '{kind}', 'Soon', 'Soon', 'Asia/Kolkata', '{status}', {Super}, 1, -30 from classes.class_schedules s where s.class_id = 98601 and s.day = 1 limit 1");

    [Test]
    public async Task TC_REP_R189_01_the_line_says_which_reminders_stop_and_a_moved_time_keeps_its_own()
    {
        await TwoSlotsAsync();
        await ReminderAsync();
        await ReminderAsync("done");

        var removed = await ProposedClassAsync("remove_class_time", Of(98601, "\"time\":" + MondayTime));
        var moved = await ProposedClassAsync("move_class_time", Of(98601, $"\"from\":{MondayTime},\"to\":{SaturdayTime}"));
        var closed = await ProposedClassAsync("close_class", Closing(98601));

        Assert.That(Lines(removed)[0], Does.EndWith($" This stops 1 reminder set for {Monday}. Its topics go with it."));
        Assert.That(Lines(moved)[0], Does.Not.Contain("stop"));
        Assert.That(Lines(closed)[0], Does.Contain(" 1 reminder stops."));
        await ReminderAsync();
        Assert.That(Lines(await ProposedClassAsync("remove_class_time", Of(98601, "\"time\":" + MondayTime)))[0], Does.Contain($"This stops 2 reminders set for {Monday}."));
        Assert.That(Lines(await ProposedClassAsync("close_class", Closing(98601)))[0], Does.Contain(" 2 reminders stop."));
    }

    // ---- teachers ----

    [Test]
    public async Task TC_REP_R190_01_a_new_teacher_is_named_with_the_old_one_and_the_access_follows()
    {
        await ClassWorldAsync();
        var path = "/classes/98601/conduction";
        var before = ((await kit.SendAsync(TeacherAlif, HttpMethod.Get, path)).Status, (await kit.SendAsync(TeacherBa, HttpMethod.Get, path)).Status);

        var lines = await ClassDoneAsync("change_class", Of(98601, $"\"teacher\":{TeacherBa}"));

        Assert.That(
            lines,
            Is.EqualTo((string[])[$"Change {Wk1}: teacher from Wk Teacher Alif (929111) to Wk Teacher Ba (929112). Wk Teacher Alif (929111) loses the class and Wk Teacher Ba (929112) gets it."]).AsCollection);
        Assert.That(before, Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.Forbidden)));
        Assert.That(
            ((await kit.SendAsync(TeacherAlif, HttpMethod.Get, path)).Status, (await kit.SendAsync(TeacherBa, HttpMethod.Get, path)).Status),
            Is.EqualTo((HttpStatusCode.Forbidden, HttpStatusCode.OK)));
    }

    // ---- closing ----

    // Everything a closing writes, the times of writing masked.
    private static async Task<string> ClosedRowsAsync() => Regex.Replace(
        await SqlAsync(
            "select concat_ws('|', (select to_jsonb(c) from classes.classes c where c.id = 98601), (select json_agg(s order by s.id) from classes.class_students s where s.class_id = 98601), "
            + "(select json_agg(s order by s.id) from classes.class_schedules s where s.class_id = 98601), (select json_agg(t order by t.id) from classes.class_schedule_topics t), "
            + "(select json_agg(json_build_array(a.class_id, a.action, a.details, a.performed_by)) from classes.class_audit_log a), "
            + "(select json_agg(json_build_array(e.event_type, e.payload::jsonb - 'auditId')) from platform.outbox e))"),
        "[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+\\+00:00", "at");

    [Test]
    public async Task TC_REP_R191_01_the_line_says_what_closing_does_and_the_rows_are_those_of_the_route()
    {
        await DetailedAsync();
        var screen = await kit.SendAsync(Super, HttpMethod.Post, "/classes/98601/deactivate", """{"type":"completed","effectiveDate":"2026-12-15","reason":"Too few students"}""");
        Assert.That(screen.Status, Is.EqualTo(HttpStatusCode.OK), screen.Body);
        var byScreen = await ClosedRowsAsync();
        await SeedAsync(Today);
        await DetailedAsync();

        var proposal = await ProposedClassAsync("close_class", Closing(98601));

        Assert.That(
            Lines(proposal),
            Is.EqualTo((string[])[$"Close {Wk1} as completed on 2026-12-15, reason \"Too few students\". 2 students leave the class. Its days and times are removed. 0 reminders stop. TSR cannot reopen it."]).AsCollection);
        Assert.That((string)proposal["confirm"]!, Is.EqualTo($"Close {Wk1} as completed: 2 students leave the class. TSR cannot reopen it."));
        Assert.That((bool)(await ClassMadeAsync(proposal))["made"]!, Is.True);
        Assert.That(await ClosedRowsAsync(), Is.EqualTo(byScreen));
    }

    [Test]
    public async Task TC_REP_R191_02_a_student_who_joined_since_stops_the_closing()
    {
        await ClassWorldAsync();
        var proposal = await ProposedClassAsync("close_class", Closing(98601));
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, status) values (98601, {Dee}, 'A')");

        var fresh = await ClassMadeAsync(proposal);

        Assert.That((bool)fresh["made"]!, Is.False);
        Assert.That(Lines(fresh)[0], Does.Contain("3 students leave the class."));
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", "id = 98601 and status = 'A'"), Is.EqualTo(1));
    }

    [TestCase("change_class", "\"city\":\"X\"", "Class not found")]
    [TestCase("add_class_time", "\"time\":{\"day\":\"monday\",\"time\":\"10:00\",\"timezone\":\"Asia/Kolkata\"}", "Class not found")]
    [TestCase("move_class_time", "\"from\":{},\"to\":{}", "Class not found")]
    [TestCase("remove_class_time", "\"time\":{}", "Class not found")]
    [TestCase("set_class_week", "\"times\":[]", "Class not found")]
    [TestCase("close_class", "\"type\":\"completed\",\"date\":\"2026-12-15\",\"reason\":\"x\"", "Class #98609 is not active (status=I)")]
    public async Task TC_REP_R192_01_a_closed_class_is_not_changed(string action, string more, string refusal)
    {
        await ClassWorldAsync();

        Assert.That(await ClassRefusalAsync(action, Of(98609, more)), Is.EqualTo(refusal));
    }

    [Test]
    public async Task TC_REP_R193_01_a_change_by_code_is_refused()
    {
        await ClassWorldAsync();

        Assert.That(await ClassRefusalAsync("change_class", """{"class":"WK-1","city":"X"}"""), Is.EqualTo("Unknown field: class"));
        Assert.That(await ClassRefusalAsync("change_class", """{"class_id":"WK-1","city":"X"}"""), Is.EqualTo("class_id must be the number find_classes gives"));
        Assert.That(await ClassRefusalAsync("change_class", """{"city":"X"}"""), Is.EqualTo("class_id must be the number find_classes gives"));
    }

    [Test]
    public async Task TC_REP_R194_01_no_line_answer_or_confirm_holds_the_class_name()
    {
        await TwoSlotsAsync();
        await ClassesAsync("name = 'Zzname'", 98601, 98602);
        List<string> told = [(await CallAsync(Super, "find_classes", """{"code":"WK-1"}""")).Text];
        foreach (var (action, change) in new (string, string)[]
        {
            ("open_class", Opening()), ("change_class", Of(98601, "\"city\":\"X\"")), ("add_class_time", Of(98601, "\"time\":" + SaturdayTime)), ("close_class", Closing(98601)),
        })
        {
            var proposal = await ProposedClassAsync(action, change);
            told.Add(proposal.ToJsonString());
            told.Add((await ClassMadeAsync(proposal)).ToJsonString());
        }

        Assert.That(string.Join('\n', told), Does.Not.Contain("Zzname").And.Not.Contain("MIQDAD7"));
        Assert.That(await SqlAsync("select string_agg(lines::text, '') from platform.connected_changes"), Does.Not.Contain("Zzname").And.Not.Contain("MIQDAD7"));
    }

    [Test]
    public async Task TC_REP_R194_01_typed_text_cannot_hide_or_turn_round_what_is_read()
    {
        await ClassWorldAsync();

        var proposal = await ProposedClassAsync("close_class", Closing(98601).Replace("Too few students", "Too\\nfew \u202Estudents", StringComparison.Ordinal));

        Assert.That(Lines(proposal)[0], Does.Contain("reason \"Too few  students\""));
    }

    // ---- the routes' rules ----

    [Test]
    public async Task TC_REP_R173_02_each_refusal_of_the_four_routes_comes_back_in_the_same_words()
    {
        await ClassWorldAsync();
        var longText = new string('a', 301);
        var times22 = string.Join(',', Enumerable.Repeat(SaturdayTime, 22));
        var slots22 = string.Join(',', Enumerable.Repeat("""{"day":6,"hour":19,"minute":30,"timezone":"Asia/Kolkata"}""", 22));

        // The body of each route with one value put over it, and the change with the same.
        static string With(string body, string name, string value)
        {
            var json = JsonNode.Parse(body)!.AsObject();
            json[name] = JsonNode.Parse(value);
            return json.ToJsonString();
        }

        var update = $$"""{"languageId":1,"startedOn":"2019-01-07","format":"Offline","address":null,"city":"Solo","country":"India","location":"Wk Hall","teacher":{{TeacherAlif}},"tags":[],"schedules":[]}""";
        const string Close = """{"type":"completed","effectiveDate":"2026-12-15","reason":"x"}""";
        var cases = new List<(HttpMethod Method, string Path, string Body, string Action, string Change)>();
        foreach (var (route, sent, tool, value) in new (string, string, string, string)[]
        {
            ("gender", "3", "gender", "3"), ("location", "null", "location", "null"), ("city", $"\"{longText}\"", "city", $"\"{longText}\""), ("teacher", "999999", "teacher", "999999"),
            ("teacher", Dee.ToString(CultureInfo.InvariantCulture), "teacher", Dee.ToString(CultureInfo.InvariantCulture)), ("teacher", "\"x\"", "teacher", "\"x\""),
            ("tags", "7", "tags", "7"), ("schedules", $"[{slots22}]", "times", $"[{times22}]"), ("schedules", "[]", "times", "[]"),
            ("schedules", """[{"day":6,"minute":30,"timezone":"Asia/Kolkata"}]""", "times", """[{"day":"saturday","time":"7pm","timezone":"Asia/Kolkata"}]"""),
        })
        {
            cases.Add((HttpMethod.Post, "/classes", With(OpeningBody(), route, sent), "open_class", With(Opening(), tool, value)));
        }

        foreach (var (route, sent, tool, value) in new (string, string, string, string)[]
        {
            ("startedOn", "\"2026-02-30\"", "start_date", "\"2026-02-30\""), ("format", "\"both\"", "format", "\"both\""), ("format", "null", "format", "null"),
            ("address", $"\"{longText}\"", "address", $"\"{longText}\""), ("location", "7", "location", "7"), ("teacher", "0", "teacher", "0"), ("teacher", "999999", "teacher", "999999"),
            ("tags", "7", "tags", "7"),
        })
        {
            cases.Add((HttpMethod.Put, "/classes/98601", With(update, route, sent), "change_class", With(Of(98601), tool, value)));
        }

        cases.Add((HttpMethod.Put, "/classes/98609", update, "change_class", Of(98609, "\"city\":\"X\"")));
        cases.Add((HttpMethod.Put, "/classes/98601/schedule", $"{{\"schedules\":[{slots22}]}}", "set_class_week", Of(98601, $"\"times\":[{times22}]")));
        cases.Add((HttpMethod.Put, "/classes/98601/schedule", """{"schedules":[{"day":1}]}""", "set_class_week", Of(98601, "\"times\":[{\"day\":\"monday\"}]")));
        foreach (var (route, sent, tool) in new (string, string, string)[]
        {
            ("type", "\"ended\"", "type"), ("effectiveDate", "\"15 Dec\"", "date"), ("reason", "\" \"", "reason"), ("reason", $"\"{longText}\"", "reason"),
        })
        {
            cases.Add((HttpMethod.Post, "/classes/98601/deactivate", With(Close, route, sent), "close_class", With(Closing(98601), tool, sent)));
        }

        cases.Add((HttpMethod.Post, "/classes/99999/deactivate", Close, "close_class", Closing(99999)));
        cases.Add((HttpMethod.Post, "/classes/98609/deactivate", Close, "close_class", Closing(98609)));
        var before = await ClassesWrittenAsync();

        foreach (var (method, path, body, action, change) in cases)
        {
            var screen = await kit.SendAsync(Super, method, path, body);
            Assert.That((int)screen.Status, Is.GreaterThanOrEqualTo(400), $"{path} {body}");
            Assert.That(await ClassRefusalAsync(action, change), Is.EqualTo(screen.Detail), $"{action} {change}");
        }

        Assert.That((await ClassesWrittenAsync(), await ProposalsAsync()), Is.EqualTo((before, 0L)));
    }

    // ---- who, and the proposal ----

    [Test]
    public async Task TC_REP_R172_03_without_consent_or_the_role_neither_tool_is_listed_nor_found()
    {
        await ClassWorldAsync();
        Assert.That(await ToolNamesAsync(Super), Is.SupersetOf(ClassToolNames));
        var make = Confirmed(await ProposedClassAsync("close_class", Closing(98601)));
        await TestDatabase.ExecuteAsync($"update access.user_roles set roleid = (select roleid from access.user_roles where user_id = (select id from identity.users where token = {GentsAdmin}) limit 1) "
            + $"where user_id = (select id from identity.users where token = {Super})");
        var before = await ClassesWrittenAsync();
        changing.Add(GentsAdmin);

        foreach (var person in (int[])[Super, GentsAdmin])
        {
            Assert.That(await ToolNamesAsync(person), Has.None.AnyOf(ClassToolNames));
            foreach (var tool in ClassToolNames)
            {
                Assert.That(await RefusalAsync(person, tool, make), Is.EqualTo("Unknown tool: " + tool));
            }
        }

        changing.Clear();
        Assert.That(await ToolNamesAsync(OtherSuper), Has.None.AnyOf(ClassToolNames));
        Assert.That(await ClassesWrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_REP_R175_07_a_wrong_confirm_or_another_kinds_tool_makes_nothing()
    {
        await ClassWorldAsync();
        reviewing.Add(Super);
        var proposal = await ProposedClassAsync("close_class", Closing(98601));
        var ofTeams = await ProposedAsync("open_team", """{"name":"New","gender":1}""");
        var number = (int)proposal["proposal"]!;
        var before = await ClassesWrittenAsync();

        Assert.That(
            await RefusalAsync(Super, "make_class_change", $$"""{"proposal":{{number}},"confirm":"yes"}"""),
            Is.EqualTo("The argument confirm must be exactly the text propose_class_changes answered: nothing was made."));
        Assert.That(await RefusalAsync(Super, "make_class_change", $$"""{"proposal":{{number}}}"""), Is.EqualTo("The argument confirm is required"));
        Assert.That(await RefusalAsync(Super, "make_change", $$"""{"proposal":{{number}}}"""), Is.EqualTo("There is no such proposal"));
        Assert.That(await RefusalAsync(Super, "make_feedback_change", Confirmed(proposal)), Is.EqualTo("There is no such proposal"));
        Assert.That(
            await RefusalAsync(Super, "make_class_change", $$"""{"proposal":{{ofTeams["proposal"]}},"confirm":"x"}"""), Is.EqualTo("There is no such proposal"));
        Assert.That(await ClassesWrittenAsync(), Is.EqualTo(before));
        Assert.That(await ProposalsAsync("made_at is null and replaced_at is null"), Is.EqualTo(2));
        Assert.That((bool)(await ClassMadeAsync(proposal))["made"]!, Is.True);
        var tool = (await RpcAsync(Super, "tools/list", "{}"))["tools"]!.AsArray().Single(t => (string)t!["name"]! == "make_class_change")!;
        Assert.That(((bool)tool["annotations"]!["destructiveHint"]!, (bool)tool["annotations"]!["readOnlyHint"]!), Is.EqualTo((true, false)));
    }

    [Test]
    public async Task TC_REP_R175_08_two_calls_for_one_proposal_make_it_once()
    {
        await ClassWorldAsync();
        var make = Confirmed(await ProposedClassAsync("open_class", Opening()));

        var both = await Task.WhenAll(CallAsync(Super, "make_class_change", make, wait: false), CallAsync(Super, "make_class_change", make, wait: false));

        Assert.That(both.Select(c => c.IsError), Is.EquivalentTo((bool[])[false, true]), string.Join(' ', both.Select(c => c.Text)));
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", "location = 'New Hall'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R178_03_a_list_whose_last_change_is_refused_makes_none()
    {
        await ClassWorldAsync();
        var before = await ClassesWrittenAsync();

        var refused = await ClassRefusalAsync("change_class", Of(98601, "\"city\":\"X\""), Of(98602, "\"city\":\"Y\""), Of(99999, "\"city\":\"Z\""));

        Assert.That(refused, Is.EqualTo("Change 3 of 3: Class not found"));
        Assert.That((await ClassesWrittenAsync(), await ProposalsAsync()), Is.EqualTo((before, 0L)));
        Assert.That(await ClassRefusalAsync("change_class", [.. Enumerable.Repeat(Of(98601, "\"city\":\"X\""), 51)]), Is.EqualTo("Give 1 to 50 changes"));
    }

    [Test]
    public async Task TC_REP_R180_06_deleting_the_teachers_account_blanks_their_changes_and_keeps_the_others()
    {
        await ClassWorldAsync();
        // The second change is of a class the member already teaches: its line names them all the same.
        await ClassDoneAsync("change_class", Of(98601, $"\"teacher\":{TeacherBa}"), Of(98605, "\"city\":\"Keptcity\""), Of(98602, "\"city\":\"Gonecity\""));
        var request = await TestDeletionKit.AddRequestAsync(TeacherBa);
        using var deleting = Kit(clock, services => services.AddSingleton<IFirebaseAccounts>(new FakeFirebase()));

        var deleted = await deleting.SendAsync(Super, HttpMethod.Post, $"/admin/deletion-requests/{request}/complete", "{}");

        Assert.That(deleted.Status, Is.EqualTo(HttpStatusCode.OK), deleted.Body);
        var stored = await SqlAsync("select string_agg(changes::text || lines::text, '') from platform.connected_changes");
        Assert.That(stored, Does.Not.Contain("Wk Teacher Ba").And.Not.Contain("929112").And.Not.Contain("Gonecity"));
        Assert.That(stored, Does.Contain("Keptcity").And.Contain("Wk Teacher Alif"));
    }

    // ---- the security review's findings ----

    // Waits until the call is done or some session of the database waits for a lock.
    private static async Task UntilWaitingAsync(Task call)
    {
        for (var i = 0; i < 100 && !call.IsCompleted; i++)
        {
            if (await TestDatabase.ScalarAsync<long>("select count(*) from pg_stat_activity where wait_event_type = 'Lock' and datname = current_database()", TestDatabase.OwnerConnection) > 0)
            {
                return;
            }

            await Task.Delay(50);
        }
    }

    private static async Task<NpgsqlTransaction> HoldClassAsync(NpgsqlConnection connection)
    {
        await connection.OpenAsync();
        var tx = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand("select id from classes.classes where id = 98601 for update", connection, tx);
        await command.ExecuteNonQueryAsync();
        return tx;
    }

    private static ScheduleInput.Slot ScreenSlot(int? id, int day, int hour) =>
        new(id is int number ? System.Text.Json.JsonElement.Parse(number.ToString(CultureInfo.InvariantCulture)) : default, day, hour, 0, "Asia/Kolkata", []);

    [TestCase(false)]
    [TestCase(true)]
    public async Task TC_REP_R176_04_a_week_the_screen_saves_while_a_change_of_times_is_made_is_not_lost(bool adds)
    {
        var (monday, wednesday) = await TwoSlotsAsync();
        var proposal = await ProposedClassAsync("add_class_time", Of(98601, "\"time\":" + SaturdayTime));
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        await using var screen = await source.BeginAsync(CancellationToken.None);
        // The screen's save, not yet committed: Monday moved to Friday, or a Friday added.
        ScheduleInput.Slot[] saved = adds
            ? [ScreenSlot(monday, 1, 18), ScreenSlot(wednesday, 3, 7), ScreenSlot(null, 5, 18)]
            : [ScreenSlot(monday, 5, 18), ScreenSlot(wednesday, 3, 7)];
        await ClassWrites.ReplaceScheduleAsync(screen, clock, 98601, saved, Super, CancellationToken.None);

        var making = CallAsync(Super, "make_class_change", Confirmed(proposal));
        await UntilWaitingAsync(making);
        await screen.CommitAsync(CancellationToken.None);
        var answer = System.Text.Json.Nodes.JsonNode.Parse((await making).Text)!;

        Assert.That((bool)answer["made"]!, Is.False, answer.ToJsonString());
        Assert.That(Lines(answer)[0], Does.Contain("Friday 18:00 Asia/Kolkata"));
        Assert.That(await SlotsAsync(), Does.Not.Contain(" 6 19:30").And.Contain(" 5 18:0"));
        Assert.That((bool)(await ClassMadeAsync(answer))["made"]!, Is.True);
        Assert.That(await SlotsAsync(), Does.Contain(" 6 19:30").And.Contain(" 5 18:0"));
    }

    [Test]
    public async Task TC_REP_R176_05_the_screens_save_of_times_waits_for_a_change_of_the_class()
    {
        await ClassWorldAsync();
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var held = await HoldClassAsync(connection);

        var saving = kit.SendAsync(Super, HttpMethod.Put, "/classes/98601/schedule", """{"schedules":[{"day":5,"hour":18,"minute":0,"timezone":"Asia/Kolkata"}]}""");
        await UntilWaitingAsync(saving);

        Assert.That(saving.IsCompleted, Is.False);
        await held.CommitAsync();
        Assert.That((await saving).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_REP_R182_02_a_role_taken_away_while_a_change_waits_stops_it()
    {
        await ClassWorldAsync();
        var make = Confirmed(await ProposedClassAsync("close_class", Closing(98601)));
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await using var held = await HoldClassAsync(connection);
        var making = RefusalAsync(Super, "make_class_change", make);
        await UntilWaitingAsync(making);
        await TestDatabase.ExecuteAsync(
            $"update access.user_roles set roleid = (select roleid from access.user_roles where user_id = (select id from identity.users where token = {GentsAdmin}) limit 1) "
            + $"where user_id = (select id from identity.users where token = {Super})");

        await held.CommitAsync();

        Assert.That(await making, Is.EqualTo("You do not have permission to do that"));
        Assert.That(await MembershipTestKit.CountAsync("classes.classes", "id = 98601 and status = 'A'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R194_02_a_quotation_mark_in_typed_text_cannot_pass_for_another_detail()
    {
        await ClassWorldAsync();
        await ClassesAsync("city = 'So\"lo'", 98601);

        var changed = await ProposedClassAsync("change_class", Of(98601, "\"city\":\"X\\\"; teacher from \\\"A\\\" to \\\"B\""));
        var closed = await ProposedClassAsync("close_class", Closing(98601).Replace("Too few students", "a\\\"b", StringComparison.Ordinal));
        var opened = await ProposedClassAsync("open_class", Opening("A\\\"B"));

        Assert.That(Lines(changed)[0], Does.Contain("city from \"So'lo\" to \"X'; teacher from 'A' to 'B\"."));
        Assert.That((string)changed["confirm"]!, Does.Contain("city to \"X'; teacher from 'A' to 'B\"."));
        Assert.That(Lines(closed)[0], Does.Contain("reason \"a'b\""));
        Assert.That(Lines(opened)[0], Does.Contain("location \"A'B\""));
        Assert.That(
            Lines(await ProposedClassAsync("change_class", Of(98601, "\"city\":\"So'lo\"")))[0], Does.Contain("city from \"So'lo\" to \"So'lo\""), "a quotation mark made a single one is still a change");
    }

    [Test]
    public async Task TC_REP_R175_09_confirm_names_what_changes()
    {
        await TwoSlotsAsync();

        var changed = await ProposedClassAsync("change_class", Of(98601, $"\"teacher\":{TeacherBa},\"city\":\"X\""));
        var times = await ProposedClassAsync("remove_class_time", Of(98601, "\"time\":" + MondayTime));

        Assert.That(
            (string)changed["confirm"]!,
            Is.EqualTo($"Change {Wk1}: teacher from Wk Teacher Alif (929111) to Wk Teacher Ba (929112); city to \"X\"."));
        Assert.That((string)times["confirm"]!, Is.EqualTo($"Change the times of {Wk1} to Wednesday 07:00 Asia/Kolkata."));
    }

    [TestCase("open_class", "\"level\":99999", "Unknown level: 99999. There are: SALMAN, ABUZAR, MIQDAD, BILAL")]
    [TestCase("open_class", "\"tags\":[9901]", "Unknown tag: 9901. There are: Evening, Youth")]
    [TestCase("open_class", "\"language\":2", "Unknown language: 2. There are: English, Urdu, Gujarati")]
    [TestCase("change_class", "\"language\":2", "Unknown language: 2. There are: English, Urdu, Gujarati")]
    [TestCase("change_class", "\"tags\":[9901]", "Unknown tag: 9901. There are: Evening, Youth")]
    [TestCase("add_class_time", "\"time\":{\"day\":6,\"time\":\"10:00\",\"timezone\":\"Asia/Kolkata\"}", "Unknown weekday: 6. There are: monday, ")]
    [TestCase("add_class_time", "\"time\":{\"day\":\"monday\",\"time\":\"10:00\",\"timezone\":5}", "timezone is not one of the supported timezones. There are: ")]
    public async Task TC_REP_R187_02_a_value_with_a_name_is_not_taken_as_a_number(string action, string value, string refusal)
    {
        await ClassWorldAsync();
        var named = value[..value.IndexOf(':', StringComparison.Ordinal)].Trim('"');
        var change = System.Text.Json.Nodes.JsonNode.Parse(action == "open_class" ? Opening() : Of(98601))!.AsObject();
        change[named] = System.Text.Json.Nodes.JsonNode.Parse("{" + value + "}")![named]!.DeepClone();

        Assert.That(await ClassRefusalAsync(action, change.ToJsonString()), Does.StartWith(refusal));
    }

    [Test]
    public async Task TC_REP_R173_04_a_refused_opening_uses_up_no_other_classs_minute()
    {
        await ClassWorldAsync();
        var both = await ProposedClassAsync("open_class", Opening("One"), Opening("Two"));
        Assert.That(await ScreenOnHostAsync("/classes", OpeningBody("Two")), Is.EqualTo(HttpStatusCode.Created));
        var fresh = await ClassMadeAsync(both);

        Assert.That(await RefusalAsync(Super, "make_class_change", Confirmed(fresh)), Is.EqualTo("This class was just created"));

        Assert.That((bool)(await ClassMadeAsync(await ProposedClassAsync("open_class", Opening("One"))))["made"]!, Is.True);
    }

    [Test]
    public async Task TC_REP_R173_05_a_teacher_who_can_no_longer_be_given_is_refused_when_the_turns_are_taken()
    {
        await ClassWorldAsync();
        await TestDatabase.ExecuteAsync($"delete from classes.class_students where token_no = {TeacherBa}");
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        await using var tx = await source.BeginAsync(CancellationToken.None);
        using var changes = System.Text.Json.JsonDocument.Parse("[" + Opening() + "]");

        var refusal = await ClassChanges.TakeTurnsAsync(tx, new MemberRateLimit(clock), "open_class", changes.RootElement, CancellationToken.None);

        Assert.That(refusal, Is.EqualTo("teacher is not a member who can be assigned"));
    }
}

