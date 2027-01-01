using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Changing, cancelling and recording a meeting, and the people added by hand (TEAM R23 to R26, R57, R59 to R65, R69).</summary>
public sealed partial class MeetingsTests
{
    private static string Marks(params (int Token, string? Mark)[] marks) =>
        new JsonArray([.. marks.Select(m => (JsonNode)new JsonObject { ["number"] = m.Token, ["mark"] = m.Mark })]).ToJsonString();

    private Task<MembershipTestKit.Reply> RecordAsync(int id, int caller, string marks = "[]", string? minutes = null) =>
        kit.SendAsync(caller, HttpMethod.Post, $"{Meetings}/{id}/record", new JsonObject { ["marks"] = JsonNode.Parse(marks), ["minutes"] = minutes }.ToJsonString());

    private Task<MembershipTestKit.Reply> CancelAsync(int id, int caller, string reason = "No room", string scope = "one") =>
        kit.SendAsync(caller, HttpMethod.Post, $"{Meetings}/{id}/cancel", new JsonObject { ["reason"] = reason, ["scope"] = scope }.ToJsonString());

    private Task<MembershipTestKit.Reply> ChangeAsync(int id, int caller, string json) => kit.SendAsync(caller, HttpMethod.Patch, $"{Meetings}/{id}", json);

    private Task<MembershipTestKit.Reply> InviteAsync(int id, int number, int caller) => kit.SendAsync(caller, HttpMethod.Post, $"{Meetings}/{id}/people", $$"""{"number":{{number}}}""");

    private Task<MembershipTestKit.Reply> UninviteAsync(int id, int number, int caller) => kit.SendAsync(caller, HttpMethod.Delete, $"{Meetings}/{id}/people/{number}");

    private Task<MembershipTestKit.Reply> LookUpAsync(int id, string number, int caller) => kit.SendAsync(caller, HttpMethod.Get, $"{Meetings}/{id}/person?number={number}");

    // Three weekly dates from the past one: 1, 8 and 15 March.
    private async Task<List<int>> WeeklyAsync()
    {
        var body = TeamBody(Past);
        body["repeat"] = new JsonObject { ["every"] = "weekly", ["until"] = "2027-03-15" };
        await ScheduledAsync(Coord, body);
        return await IdsAsync(Coord);
    }

    private async Task<List<string>> DatesAsync() => [.. (await MineAsync(Coord)).Select(m => $"{m["date"]} {m["time"]} {m["status"]}")];

    [Test]
    public async Task TC_R23_01_adding_and_taking_off_change_only_that_meetings_list()
    {
        var id = await TeamMeetingAsync();
        var other = await TeamMeetingAsync("2027-03-15");

        var added = await InviteAsync(id, Guest, Coord);
        var removed = await UninviteAsync(id, Member, DataAdmin);

        Assert.That(added.Status, Is.EqualTo(HttpStatusCode.OK), added.Body);
        Assert.That(removed.Status, Is.EqualTo(HttpStatusCode.OK), removed.Body);
        Assert.That(Names(await OpenAsync(id, Coord)), Is.EqualTo(Of("Mt Coord", "Mt Data", "Mt Guest", "Mt Standin")));
        Assert.That((string)Person(await OpenAsync(id, Coord), "Mt Guest")["invited"]!, Is.EqualTo("by_hand"));
        Assert.That(Names(await OpenAsync(other, Coord)), Is.EqualTo(Of("Mt Coord", "Mt Data", "Mt Member", "Mt Standin")));
        Assert.That(await IdsAsync(Guest), Is.EqualTo(new[] { id }));
        Assert.That(await IdsAsync(Member), Is.EqualTo(new[] { other }));
        Refused(await InviteAsync(id, Guest, Coord), HttpStatusCode.Conflict, "They are already invited.");
        Refused(await InviteAsync(id, Coord, Coord), HttpStatusCode.Conflict, "They are already invited.");
        Refused(await UninviteAsync(id, Member, Coord), HttpStatusCode.NotFound, "They are not invited to this meeting.");

        await OkAsync(Coord, HttpMethod.Post, $"{Meetings}/{id}/people", $$"""{"number":{{Member}}}""");
        Assert.That((string)Person(await OpenAsync(id, Coord), "Mt Member")["invited"]!, Is.EqualTo("by_team"));
        await OkAsync(Coord, HttpMethod.Delete, $"{Meetings}/{id}/people/{Guest}");
        Assert.That(await IdsAsync(Guest), Is.Empty);
        Assert.That(await CountAsync("access.meeting_people"), Is.Zero);
    }

    [Test]
    public async Task TC_R23_02_a_whole_member_number_answers_the_name_only_and_anything_else_is_404()
    {
        var id = await TeamMeetingAsync();

        Assert.That((await LookUpAsync(id, "931021", Coord)).Body, Is.EqualTo("""{"name":"Mt Guest"}"""));
        foreach (var number in Of("0", "93102", "931021a", "-1", "931099", "", "99999999999"))
        {
            Refused(await LookUpAsync(id, number, Coord), HttpStatusCode.NotFound, "Member not found");
        }

        Refused(await InviteAsync(id, 0, Coord), HttpStatusCode.NotFound, "Member not found");
        var request = await TestDeletionKit.AddRequestAsync(Guest);
        await OkAsync(Super, HttpMethod.Post, $"/admin/deletion-requests/{request}/complete", "{}");
        Refused(await LookUpAsync(id, "931021", Coord), HttpStatusCode.NotFound, "Member not found");
        Refused(await InviteAsync(id, Guest, Coord), HttpStatusCode.NotFound, "Member not found");
        Refused(await LookUpAsync(id, "931022", Member), HttpStatusCode.Forbidden, NotTeamRunner);
        Refused(await LookUpAsync(id, "931022", Stranger), HttpStatusCode.NotFound, NotFound);
    }

    [Test]
    public async Task TC_R23_03_the_21st_lookup_in_a_minute_is_429_and_so_is_an_add()
    {
        var id = await TeamMeetingAsync();
        for (var i = 0; i < 20; i++)
        {
            await OkAsync(Coord, HttpMethod.Get, $"{Meetings}/{id}/person?number={Guest}");
        }

        var before = await WrittenAsync();

        Refused(await LookUpAsync(id, "931021", Coord), HttpStatusCode.TooManyRequests, "Too many lookups. Please wait a minute and try again.");
        Refused(await InviteAsync(id, Guest, Coord), HttpStatusCode.TooManyRequests);
        clock.Now = clock.Now.AddMinutes(1);
        Assert.That((await LookUpAsync(id, "931021", Coord)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R24_01_a_meeting_that_has_begun_keeps_its_minutes_and_each_mark()
    {
        var id = await TeamMeetingAsync(Past);

        var reply = await RecordAsync(id, DataAdmin, Marks((Coord, "present"), (Member, "absent"), (StandIn, "excused")), " Agreed things ");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var meeting = await OpenAsync(id, Member);
        Assert.That($"{meeting["status"]}|{meeting["minutes"]}", Is.EqualTo("held|Agreed things"));
        Assert.That(meeting["people"]!.AsArray().Select(p => $"{p!["name"]}:{p["mark"]}"), Is.EqualTo(Of("Mt Coord:present", "Mt Data:", "Mt Member:absent", "Mt Standin:excused")));
    }

    [Test]
    public async Task TC_R59_01_a_meeting_that_has_not_begun_cannot_be_recorded()
    {
        var id = await TeamMeetingAsync();
        var before = await WrittenAsync();

        Refused(await RecordAsync(id, Coord), HttpStatusCode.Conflict, NotStarted);
        Assert.That((bool)(await OpenAsync(id, Coord))["can_record"]!, Is.False);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [TestCase("""[{"number":931011,"mark":"late"}]""")]
    [TestCase("""[{"number":931011}]""")]
    [TestCase("""[{"number":931011,"mark":"present"},{"number":931011,"mark":"absent"}]""")]
    [TestCase("""[{"number":931021,"mark":"absent"}]""")]
    [TestCase("""{}""")]
    public async Task TC_R24_01_bad_marks_are_422_and_nothing_is_written(string marks)
    {
        var id = await TeamMeetingAsync(Past);
        var before = await WrittenAsync();

        Refused(await RecordAsync(id, Coord, marks), HttpStatusCode.UnprocessableEntity);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R25_01_a_cancelled_meeting_is_shown_with_its_reason_and_cannot_be_recorded()
    {
        var id = await TeamMeetingAsync(Past);

        Refused(await CancelAsync(id, Coord, " "), HttpStatusCode.UnprocessableEntity, "Give a reason of 1 to 500 characters.");
        var reply = await CancelAsync(id, Coord, "No room");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var meeting = await OpenAsync(id, Member);
        Assert.That($"{meeting["status"]}|{meeting["cancel_reason"]}|{meeting["waiting"]}", Is.EqualTo("cancelled|No room|false"));
        Assert.That(await IdsAsync(Member), Is.EqualTo(new[] { id }));
        Refused(await RecordAsync(id, Coord), HttpStatusCode.Conflict, Cancelled);
        Refused(await CancelAsync(id, Coord), HttpStatusCode.Conflict, Cancelled);
        Refused(await ChangeAsync(id, Coord, """{"place":"x"}"""), HttpStatusCode.Conflict, Cancelled);
        Refused(await InviteAsync(id, Guest, Coord), HttpStatusCode.Conflict, Cancelled);
        Refused(await UninviteAsync(id, Member, Coord), HttpStatusCode.Conflict, Cancelled);
    }

    [Test]
    public async Task TC_R26_01_leaving_the_team_leaves_the_attendance_of_a_held_meeting()
    {
        var id = await TeamMeetingAsync(Past);
        await RecordAsync(id, Coord, Marks((Member, "present")), "m");

        await LeaveAsync(team, Member);

        Assert.That((string)Person(await OpenAsync(id, Coord), "Mt Member")["mark"]!, Is.EqualTo("present"));
        Assert.That((string)(await OpenAsync(id, Member))["minutes"]!, Is.EqualTo("m"), "they were invited");
        Assert.That((await RecordAsync(id, Coord)).Status, Is.EqualTo(HttpStatusCode.OK), "a correction after they left");
        Assert.That(await CountAsync("access.meeting_people", $"meeting_id = {id} and token = {Member}"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R56_01_only_the_coming_meeting_follows_who_joins_and_leaves()
    {
        var held = await TeamMeetingAsync(Past);
        var coming = await TeamMeetingAsync();
        await RecordAsync(held, Coord);

        await JoinAsync(team, Stranger);
        await LeaveAsync(team, Member);

        Assert.That(Names(await OpenAsync(coming, Coord)), Is.EqualTo(Of("Mt Coord", "Mt Data", "Mt Standin", "Mt Stranger")));
        Assert.That(Names(await OpenAsync(held, Coord)), Is.EqualTo(Of("Mt Coord", "Mt Data", "Mt Member", "Mt Standin")));
    }

    [Test]
    public async Task TC_R57_01_one_date_moves_alone_and_a_cancellation_of_the_rest_leaves_the_earlier_ones()
    {
        var ids = await WeeklyAsync();

        await OkAsync(Coord, HttpMethod.Patch, $"{Meetings}/{ids[1]}", """{"date":"2027-03-10","scope":"one"}""");
        Assert.That(await DatesAsync(), Is.EqualTo(Of("2027-03-01 11:00 planned", "2027-03-10 11:00 planned", "2027-03-15 11:00 planned")));
        Assert.That((await CancelAsync(ids[1], Coord, scope: "following")).Status, Is.EqualTo(HttpStatusCode.OK));

        Assert.That(await DatesAsync(), Is.EqualTo(Of("2027-03-01 11:00 planned", "2027-03-10 11:00 cancelled", "2027-03-15 11:00 cancelled")));
        Assert.That((string)(await OpenAsync(ids[0], Coord))["repeat_until"]!, Is.EqualTo(Past));
    }

    [Test]
    public async Task TC_R57_01_a_change_of_this_and_all_after_moves_each_and_leaves_recorded_ones()
    {
        var ids = await WeeklyAsync();
        await RecordAsync(ids[0], Coord);

        await OkAsync(Coord, HttpMethod.Patch, $"{Meetings}/{ids[1]}", """{"date":"2027-03-15","time":"09:30","place":"Hall","scope":"following"}""");

        Assert.That(await DatesAsync(), Is.EqualTo(Of("2027-03-01 11:00 held", "2027-03-15 09:30 planned", "2027-03-22 09:30 planned")));
        Assert.That((await MineAsync(Coord)).Select(m => (string?)m["place"]), Is.EqualTo(new[] { null, "Hall", "Hall" }));
        Refused(await ChangeAsync(ids[0], Coord, """{"place":"x"}"""), HttpStatusCode.Conflict, Recorded);
        Refused(await CancelAsync(ids[0], Coord), HttpStatusCode.Conflict, Recorded);
    }

    [TestCase("{}", "Nothing to change.")]
    [TestCase("""{"team_id":1}""", "The team, the group and the repeat cannot be changed.")]
    [TestCase("""{"repeat":null}""", "The team, the group and the repeat cannot be changed.")]
    [TestCase("""{"place":"x","scope":"all"}""", "scope must be one or following.")]
    [TestCase("""{"length_minutes":null}""", "The length must be 5 to 720 minutes.")]
    public async Task TC_R57_02_a_bad_change_is_422_and_nothing_is_written(string json, string detail)
    {
        var id = await TeamMeetingAsync();
        var before = await WrittenAsync();

        Refused(await ChangeAsync(id, Coord, json), HttpStatusCode.UnprocessableEntity, detail);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R57_02_a_change_is_kept_clears_with_null_and_the_same_value_writes_nothing()
    {
        var body = TeamBody(Next);
        body["place"] = "Hall";
        var id = await ScheduledAsync(Coord, body);
        var before = await WrittenAsync();

        await OkAsync(Coord, HttpMethod.Patch, $"{Meetings}/{id}", """{"place":"Hall","time":"11:00"}""");
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        await OkAsync(Coord, HttpMethod.Patch, $"{Meetings}/{id}", $$"""{"place":null,"led_by_number":{{Member}}}""");

        var meeting = await OpenAsync(id, Coord);
        Assert.That($"{meeting["place"]}|{meeting["led_by"]}|{meeting["led_by_number"]}", Is.EqualTo($"|Mt Member|{Member}"));
        Assert.That(await CountAsync("access.meeting_changes", "change = 'place' and old_value = 'Hall' and new_value is null"), Is.EqualTo(1));
        Assert.That(await CountAsync("access.meeting_changes", $"change = 'led_by_set' and token = {Member} and new_value is null"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R60_01_a_meeting_entered_with_a_past_date_is_recorded_on_that_date()
    {
        var id = await TeamMeetingAsync("2027-01-04");

        Assert.That((await RecordAsync(id, Coord, Marks((Coord, "present")))).Status, Is.EqualTo(HttpStatusCode.OK));

        var meeting = await OpenAsync(id, Coord);
        Assert.That($"{meeting["date"]}|{meeting["status"]}", Is.EqualTo("2027-01-04|held"));
    }

    [Test]
    public async Task TC_R61_01_a_correction_keeps_the_old_minutes_and_marks_with_who_and_when()
    {
        var id = await TeamMeetingAsync(Past);
        await RecordAsync(id, Coord, Marks((Member, "absent"), (Guest, "present")), "First");
        var events = await CountAsync("access.meeting_changes");

        var reply = await RecordAsync(id, DataAdmin, Marks((Member, "present")), "Second");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var by = await UserIdAsync(DataAdmin);
        var kept = $"changed_by = {by} and changed_at = '{clock.Now:o}'";
        Assert.That(await CountAsync("access.meeting_changes", $"change = 'minutes_corrected' and old_value = 'First' and new_value = 'Second' and {kept}"), Is.EqualTo(1));
        Assert.That(await CountAsync("access.meeting_changes", $"change = 'mark_corrected' and token = {Member} and old_value = 'absent' and new_value = 'present' and {kept}"), Is.EqualTo(1));
        Assert.That(await CountAsync("access.meeting_changes", $"change = 'person_removed' and token = {Guest} and {kept}"), Is.EqualTo(1));
        Assert.That(Names(await OpenAsync(id, Coord)), Does.Not.Contain("Mt Guest"));
        Assert.That(await CountAsync("access.meeting_changes"), Is.EqualTo(events + 3));
        await RecordAsync(id, DataAdmin, Marks((Member, "present")), "Second");
        Assert.That(await CountAsync("access.meeting_changes"), Is.EqualTo(events + 3), "the same again writes nothing");
    }

    [Test]
    public async Task TC_R62_01_somebody_who_came_uninvited_is_added_as_present()
    {
        var id = await TeamMeetingAsync(Past);

        Assert.That((await RecordAsync(id, Coord, Marks((Guest, "present")))).Status, Is.EqualTo(HttpStatusCode.OK));

        var person = Person(await OpenAsync(id, Coord), "Mt Guest");
        Assert.That($"{person["invited"]}|{person["mark"]}", Is.EqualTo("uninvited|present"));
        Refused(await RecordAsync(id, Coord, Marks((931099, "present"))), HttpStatusCode.NotFound, "Member not found");
    }

    [Test]
    public async Task TC_R63_01_an_absent_coordinator_whose_stand_in_is_present_is_represented()
    {
        var id = await GroupMeetingAsync(Past);

        await RecordAsync(id, Lead, Marks((Coord, "absent"), (StandIn, "present")));

        var meeting = await OpenAsync(id, Lead);
        Assert.That((bool)Person(meeting, "Mt Coord")["represented"]!, Is.True);
        Assert.That(meeting["people"]!.AsArray().Count(p => (bool)p!["represented"]!), Is.EqualTo(1));
        await RecordAsync(id, Lead, Marks((Coord, "present"), (StandIn, "present")));
        Assert.That((bool)Person(await OpenAsync(id, Lead), "Mt Coord")["represented"]!, Is.False);
    }

    [Test]
    public async Task TC_R63_02_one_stand_in_for_two_coordinators_represents_both()
    {
        await JoinAsync(side, StandIn);
        await OkAsync(Super, HttpMethod.Post, $"/admin/teams/{side}/members/{Coord2}/stand-in", $$"""{"token":{{StandIn}}}""");
        var id = await GroupMeetingAsync(Past);

        await RecordAsync(id, Lead, Marks((StandIn, "present")));

        var meeting = await OpenAsync(id, Lead);
        Assert.That(Person(meeting, "Mt Standin")["stands_in_for"]!.ToJsonString(), Is.EqualTo("""["Mt Coord","Mt Second"]"""));
        Assert.That(meeting["people"]!.AsArray().Where(p => (bool)p!["represented"]!).Select(p => (string)p!["name"]!), Is.EqualTo(Of("Mt Coord", "Mt Second")));
    }

    [Test]
    public async Task TC_R64_01_who_joins_after_the_record_has_no_row_about_them()
    {
        var id = await TeamMeetingAsync(Past);
        await RecordAsync(id, Coord);

        await JoinAsync(team, Stranger);

        Assert.That(await CountAsync("access.meeting_people", $"token = {Stranger}"), Is.Zero);
        Assert.That(await CountAsync("access.meeting_people", $"meeting_id = {id}"), Is.EqualTo(4));
    }

    [Test]
    public async Task TC_R65_01_somebody_left_unmarked_is_not_marked()
    {
        var id = await TeamMeetingAsync(Past);

        await RecordAsync(id, Coord, Marks((Coord, "present"), (Member, null)));

        var meeting = await OpenAsync(id, Coord);
        Assert.That(Person(meeting, "Mt Member")["mark"], Is.Null);
        Assert.That(await CountAsync("access.meeting_people", "mark is null"), Is.EqualTo(3));
    }

    [Test]
    public async Task TC_R69_01_a_meeting_past_its_end_is_waiting_for_those_who_may_record_it_only()
    {
        var over = await TeamMeetingAsync(Past);
        var running = await ScheduledAsync(Coord, TeamBody(Past, clock.Now.AddMinutes(-15).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
        var coming = await TeamMeetingAsync();

        Assert.That((await MineAsync(Coord)).Select(m => $"{m["id"]}:{m["waiting"]}"), Is.EqualTo(Of($"{over}:true", $"{running}:false", $"{coming}:false")));
        Assert.That((await MineAsync(Member)).Select(m => (bool)m["waiting"]!), Is.All.False);
    }

    private static Task<int> UserIdAsync(int token) =>
        TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {token}", TestDatabase.OwnerConnection);

    [Test]
    public async Task TC_R57_04_who_leads_this_and_all_after_it_must_be_invited_to_each()
    {
        var body = GroupBody(Next);
        body["repeat"] = new JsonObject { ["every"] = "weekly", ["until"] = "2027-03-22" };
        var first = await ScheduledAsync(Lead, body);
        await OkAsync(Lead, HttpMethod.Post, $"{Meetings}/{first}/people", $$"""{"number":{{Guest}}}""");
        var before = await WrittenAsync();

        Refused(await kit.SendAsync(Lead, HttpMethod.Patch, $"{Meetings}/{first}", $$"""{"led_by_number":{{Guest}},"scope":"following"}"""),
            HttpStatusCode.UnprocessableEntity, "Choose somebody invited to each of these meetings to lead them.");
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        Assert.That(await CountAsync("access.meetings", "led_by is not null"), Is.Zero);

        await OkAsync(Lead, HttpMethod.Patch, $"{Meetings}/{first}", $$"""{"led_by_number":{{Guest}},"scope":"one"}""");
        Assert.That(await CountAsync("access.meetings", $"led_by = {Guest}"), Is.EqualTo(1));
        await OkAsync(Lead, HttpMethod.Patch, $"{Meetings}/{first}", $$"""{"led_by_number":{{Coord}},"scope":"following"}""");
        Assert.That(await CountAsync("access.meetings", $"led_by = {Coord}"), Is.EqualTo(3));
    }
}
