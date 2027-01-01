using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Finding people and reading what someone's teams are and were (TEAM R4, R14, R16, R19).</summary>
public sealed partial class TeamsTests
{
    private const int TwinOne = 930021;
    private const int TwinTwo = 930022;

    private async Task<List<JsonNode>> SearchAsync(string q, int caller = Super)
    {
        var reply = await GetAsync($"{Teams}/people?q={Uri.EscapeDataString(q)}", caller);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return [.. reply.Json!["people"]!.AsArray().Select(p => p!)];
    }

    private static async Task AddTwinsAsync()
    {
        var one = await MembershipTestKit.AddMemberAsync(TwinOne, "Tm Twin", "1");
        await MembershipTestKit.AddMemberAsync(TwinTwo, "Tm Twin", "1");
        await TestDatabase.ExecuteAsync(
            $"update membership.member_profiles set city = 'Twin City', mobile = '+15550930021' where user_id = {one}; "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"(9301, 'TM-B', 1, 'tml9301', 'Secret Class Name B', 3, {Plain}, 1, 'Offline', 'A', {Plain}), "
            + $"(9302, 'TM-A', 1, 'tml9302', 'Secret Class Name A', 3, {Plain}, 1, 'Offline', 'A', {Plain}), "
            + $"(9303, 'TM-T', 1, 'tml9303', 'Secret Class Name T', 3, {TwinOne}, 1, 'Offline', 'A', {Plain}), "
            + $"(9304, 'TM-X', 1, 'tml9304', 'Secret Class Name X', 3, {TwinOne}, 1, 'Offline', 'I', {Plain}); "
            + "insert into classes.class_students (class_id, token_no, joined_on, status, removed_at) values "
            + $"(9301, {TwinOne}, current_date, 'A', null), (9302, {TwinOne}, current_date, 'A', null), (9304, {TwinOne}, current_date, 'A', null), "
            + $"(9303, {TwinOne}, current_date, 'I', null), (9302, {TwinTwo}, current_date, 'A', now())");
    }

    [Test]
    public async Task TC_R16_01_two_accounts_with_one_name_are_told_apart_and_no_phone_email_or_class_name_leaves_the_server()
    {
        await AddTwinsAsync();
        var team = await TeamAsync("Twins team");
        await AddedAsync(team, TwinOne, "coordinator");

        var search = await GetAsync($"{Teams}/people?q=tm%20twin");
        var byNumber = await SearchAsync(TwinTwo.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var person = await GetAsync($"{Teams}/people/{TwinOne}");

        var people = search.Json!["people"]!.AsArray();
        Assert.That(people[0]!.ToJsonString(), Is.EqualTo(
            $$"""{"token":{{TwinOne}},"name":"Tm Twin","city":"Twin City","attends":["TM-A","TM-B"],"teaches":["TM-T"],"teams":[{"team_id":{{team}},"team_name":"Twins team","gender":1,"position":"coordinator"}]}"""));
        Assert.That(people[1]!.ToJsonString(), Is.EqualTo($$"""{"token":{{TwinTwo}},"name":"Tm Twin","city":null,"attends":[],"teaches":[],"teams":[]}"""));
        Assert.That(byNumber.Select(p => (int)p["token"]!), Is.EqualTo(new[] { TwinTwo }));
        Assert.That(person.Json!["person"]!.ToJsonString(), Is.EqualTo(people[0]!.ToJsonString()));
        foreach (var body in new[] { search.Body, person.Body, (await GetAsync(Teams)).Body })
        {
            Assert.That(body, Does.Not.Contain("15550930021").And.Not.Contain("@").And.Not.Contain("Secret Class Name"));
        }
    }

    [Test]
    public async Task TC_R16_01_search_takes_name_or_member_number_from_two_characters_and_gives_at_most_20()
    {
        for (var i = 0; i < 25; i++)
        {
            await MembershipTestKit.AddMemberAsync(930100 + i, "Tm Many " + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture), "2");
        }

        Assert.That(await SearchAsync(" T "), Is.Empty);
        Assert.That(await SearchAsync(string.Empty), Is.Empty);
        Assert.That(await SearchAsync("Tm Many"), Has.Count.EqualTo(20));
        Assert.That(await SearchAsync("%%"), Is.Empty, "a typed % matches itself");
        Assert.That(await SearchAsync(MembershipTestKit.EmailOf(Ann)), Is.Empty, "email is not searched");
        await MembershipTestKit.AddMemberAsync(930150, new string('z', 100), "1");
        Assert.That(await SearchAsync(new string('z', 150)), Has.Count.EqualTo(1), "only the first 100 characters count");
        Refused(await GetAsync($"{Teams}/people?q=a%00b"), HttpStatusCode.UnprocessableEntity);
        Refused(await GetAsync($"{Teams}/people/0"), HttpStatusCode.NotFound, "Member not found");
        Refused(await GetAsync($"{Teams}/people/999999"), HttpStatusCode.NotFound, "Member not found");
    }

    [Test]
    public async Task TC_R16_02_a_holder_of_one_side_sees_the_person_without_the_other_sides_team()
    {
        var gents = await TeamAsync("Gents team", 1);
        var ladies = await TeamAsync("Ladies team", 2);
        await AddedAsync(gents, Bea);
        await AddedAsync(ladies, Bea, "coordinator");

        var found = (await SearchAsync("Tm Bea", HrGents)).Single();
        var person = await GetAsync($"{Teams}/people/{Bea}", HrGents);

        Assert.That(found["teams"]!.AsArray().Select(t => (string)t!["team_name"]!), Is.EqualTo(Of("Gents team")));
        Assert.That(person.Body, Does.Contain("Gents team").And.Not.Contain("Ladies team"));
    }

    [Test]
    public async Task TC_R19_01_a_person_shows_present_and_past_teams_of_the_callers_side_with_dates()
    {
        var past = await TeamAsync("Past team");
        var shut = await TeamAsync("Shut team");
        var now = await TeamAsync("Now team");
        var ladies = await TeamAsync("Ladies team", 2);
        await AddedAsync(past, Ann, "coordinator");
        await RemoveAsync(past, Ann);
        await AddedAsync(shut, Ann);
        await CloseAsync(shut);
        await AddedAsync(now, Ann, "data_administrator");
        await AddedAsync(ladies, Ann);

        var reply = await GetAsync($"{Teams}/people/{Ann}", HrGents);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var history = reply.Json!["history"]!.AsArray();
        Assert.That(history.Select(h => $"{h!["team_name"]}|{h["position"]}|{h["team_closed"]}|{(h["ended_at"] is null ? "present" : "ended")}"), Is.EqualTo(Of(
            "Now team|data_administrator|false|present", "Shut team|member|true|ended", "Past team|coordinator|false|ended")));
        Assert.That((int)history[0]!["team_id"]!, Is.EqualTo(now));
        Assert.That((int)history[0]!["gender"]!, Is.EqualTo(1));
        foreach (var row in history)
        {
            Assert.That(DateTimeOffset.Parse((string)row!["added_at"]!, System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(DateTimeOffset.UtcNow).Within(TimeSpan.FromMinutes(5)));
        }

        Assert.That((await GetAsync($"{Teams}/people/{Ann}", HrLadies)).Json!["history"]!.AsArray().Select(h => (string)h!["team_name"]!), Is.EqualTo(Of("Ladies team")));
    }

    [Test]
    public async Task TC_R14_01_a_member_reads_their_teams_with_the_others_names_no_number_and_no_team_they_left()
    {
        var gents = await TeamAsync("Gents team", 1);
        var ladies = await TeamAsync("Ladies team", 2);
        var left = await TeamAsync("Left team", 1);
        var shut = await TeamAsync("Shut team", 1);
        await AddedAsync(gents, Ann, "data_administrator");
        await AddedAsync(gents, Cal, "member");
        await AddedAsync(gents, Dee, "coordinator");
        await AddedAsync(ladies, Ann, "coordinator");
        await AddedAsync(left, Ann);
        await RemoveAsync(left, Ann);
        await AddedAsync(shut, Ann);
        await CloseAsync(shut);

        var reply = await GetAsync("/me/teams", Ann);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Is.EqualTo(
            $$"""{"teams":[{"id":{{gents}},"name":"Gents team","gender":1,"position":"data_administrator","members":[{"name":"Tm Dee","position":"coordinator","member_id":null},{"name":"Tm Cal","position":"member","member_id":null}],"my_stand_in":null,"you_stand_in_for":[],"can_schedule":true},{"id":{{ladies}},"name":"Ladies team","gender":2,"position":"coordinator","members":[],"my_stand_in":null,"you_stand_in_for":[],"can_schedule":true}],"groups":[]}"""));
        Assert.That((await GetAsync("/me/teams", Plain)).Body, Is.EqualTo("""{"teams":[],"groups":[]}"""));
    }
}
