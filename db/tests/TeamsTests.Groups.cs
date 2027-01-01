using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>Groups: chosen teams and a lead; their people are worked out at each read (TEAM R41 to R49).</summary>
public sealed partial class TeamsTests
{
    private const string Groups = "/admin/team-groups";
    private const string GroupNotFound = "Group not found";
    private const string GroupClosed = "This group is closed";
    private const string BadTeams = "Choose present teams on the same side.";

    private Task<MembershipTestKit.Reply> CreateGroupAsync(string name, int gender, int[] teams, int caller = Super) =>
        PostAsync(Groups, new JsonObject { ["name"] = name, ["gender"] = gender, ["team_ids"] = new JsonArray([.. teams.Select(t => (JsonNode)t)]) }.ToJsonString(), caller);

    private async Task<int> GroupAsync(string name, int gender = 1, params int[] teams)
    {
        var reply = await CreateGroupAsync(name, gender, teams);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return (int)reply.Json!["group"]!["id"]!;
    }

    private Task<MembershipTestKit.Reply> SetTeamsAsync(int group, params int[] teams) => PatchAsync($"{Groups}/{group}", $$"""{"team_ids":[{{string.Join(',', teams)}}]}""");

    private Task<MembershipTestKit.Reply> CloseGroupAsync(int group, int caller = Super) => PostAsync($"{Groups}/{group}/close", "{}", caller);

    private async Task<List<JsonNode>> GroupsAsync(int caller = Super)
    {
        var reply = await GetAsync(Teams, caller);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return [.. reply.Json!["groups"]!.AsArray().Select(g => g!)];
    }

    // name|number of teams coordinated.
    private static List<string> People(JsonNode group) =>
        [.. group["people"]!.AsArray().Select(p => $"{p!["name"]}|{p["coordinates"]!.AsArray().Count}")];

    private static async Task<(long Groups, long Teams, long Changes, long Events)> GroupsWrittenAsync() =>
        (await CountAsync("access.team_groups"), await CountAsync("access.team_group_teams"),
            await CountAsync("access.team_group_changes"), await CountAsync("platform.outbox", "event_type = 'access.team_group_changed'"));

    private static (HttpMethod Method, string Path, string? Json)[] GroupRoutes(int group) =>
    [
        (HttpMethod.Post, Groups, """{"name":"G","gender":1}"""),
        (HttpMethod.Patch, $"{Groups}/{group}", """{"name":"G"}"""),
        (HttpMethod.Post, $"{Groups}/{group}/close", "{}"),
    ];

    private static async Task<int> UserIdAsync(int token) =>
        await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {token}", TestDatabase.OwnerConnection);

    [Test]
    public async Task TC_R41_01_a_group_made_from_two_teams_is_listed_with_its_name_gender_teams_and_people()
    {
        var beta = await TeamAsync("Beta team");
        var alpha = await TeamAsync("Alpha team");
        await AddedAsync(beta, Ann, "coordinator");

        var reply = await CreateGroupAsync("  Both  ", 1, [beta, alpha, beta]);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var group = (int)reply.Json!["group"]!["id"]!;
        var expected = $$"""{"id":{{group}},"name":"Both","gender":1,"teams":[{"id":{{alpha}},"name":"Alpha team"},{"id":{{beta}},"name":"Beta team"}],"people":[{"token":{{Ann}},"name":"Tm Ann","lead":false,"coordinates":[{{beta}}],"stands_in":[]}]}""";
        Assert.That(reply.Json["group"]!.ToJsonString(), Is.EqualTo(expected));
        Assert.That((await GroupsAsync()).Single().ToJsonString(), Is.EqualTo(expected));
        var empty = await PostAsync(Groups, """{"name":"Empty","gender":2}""");
        Assert.That(empty.Status, Is.EqualTo(HttpStatusCode.OK), empty.Body);
        Assert.That((await GroupsAsync()).Select(g => (string)g["name"]!), Is.EqualTo(Of("Both", "Empty")), "by gender, then name");
    }

    [TestCase("""{"name":"  ","gender":1}""")]
    [TestCase("""{"gender":1}""")]
    [TestCase("""{"name":"G"}""")]
    [TestCase("""{"name":"G","gender":3}""")]
    [TestCase("""{"name":"G","gender":1,"team_ids":5}""")]
    [TestCase("""{"name":"G","gender":1,"team_ids":null}""")]
    [TestCase("""{"name":"G","gender":1,"team_ids":["1"]}""")]
    [TestCase("""{"name":"G","gender":1,"team_ids":[999999]}""")]
    public async Task TC_R41_01_a_bad_name_gender_or_list_is_422_and_nothing_is_written(string body)
    {
        var before = await GroupsWrittenAsync();

        Refused(await PostAsync(Groups, body), HttpStatusCode.UnprocessableEntity);
        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R42_01_a_new_team_with_a_like_name_or_the_same_coordinator_does_not_join_a_group()
    {
        var team = await TeamAsync("North one");
        await AddedAsync(team, Ann, "coordinator");
        await GroupAsync("North", 1, team);

        await AddedAsync(await TeamAsync("North two"), Ann, "coordinator");

        Assert.That((await GroupsAsync()).Single()["teams"]!.AsArray().Select(t => (string)t!["name"]!), Is.EqualTo(Of("North one")));
    }

    [Test]
    public async Task TC_R43_01_a_team_is_in_two_groups_and_only_a_present_team_of_the_same_side_is_taken()
    {
        var team = await TeamAsync("Shared");
        var ladies = await TeamAsync("Ladies", 2);
        var closed = await TeamAsync("Closed");
        await CloseAsync(closed);
        var one = await GroupAsync("One", 1, team);
        await GroupAsync("Two", 1, team);
        Assert.That((await GroupsAsync()).Select(g => g["teams"]!.AsArray().Count), Is.All.EqualTo(1));
        var before = await GroupsWrittenAsync();

        foreach (var bad in new[] { ladies, closed, 999999, one + 100000, 0, -1 })
        {
            Refused(await CreateGroupAsync("T", 1, [team, bad]), HttpStatusCode.UnprocessableEntity, BadTeams);
            Refused(await SetTeamsAsync(one, team, bad), HttpStatusCode.UnprocessableEntity, BadTeams);
        }

        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R43_01_closing_a_team_while_a_group_takes_it_in_leaves_no_closed_team_in_the_group()
    {
        var group = await GroupAsync("Race");
        for (var round = 0; round < 10; round++)
        {
            var team = await TeamAsync($"Round {round}");

            var both = await Task.WhenAll(SetTeamsAsync(group, team), CloseAsync(team));

            Assert.That(both[1].Status, Is.EqualTo(HttpStatusCode.OK), both[1].Body);
            Assert.That(both[0].Status, Is.AnyOf(HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity), both[0].Body);
            Assert.That(await CountAsync("access.team_group_teams", "ended_at is null"), Is.Zero);
        }
    }

    [Test]
    public async Task TC_R44_01_a_groups_people_are_the_present_coordinators_of_its_teams_each_once()
    {
        var one = await TeamAsync("One");
        var two = await TeamAsync("Two");
        await AddedAsync(one, Ann, "coordinator");
        await AddedAsync(two, Ann, "coordinator");
        await AddedAsync(one, Cal, "member");
        var several = await TeamAsync("Several");
        await AddedAsync(several, Bea, "coordinator");
        await AddedAsync(several, Dee, "coordinator");
        await AddedAsync(several, Plain, "coordinator");
        var all = await GroupAsync("All", 1, several);
        Assert.That(People((await GroupsAsync()).Single()), Is.EqualTo(Of("Tm Bea|1", "Tm Dee|1", "Tm Plain|1")), "every coordinator of a team with several");
        await CloseGroupAsync(all);
        await GroupAsync("G", 1, one, two);
        var written = await GroupsWrittenAsync();

        Assert.That((await GroupsAsync()).Single()["people"]!.ToJsonString(), Is.EqualTo($$"""[{"token":{{Ann}},"name":"Tm Ann","lead":false,"coordinates":[{{one}},{{two}}],"stands_in":[]}]"""));

        await PatchAsync($"{Teams}/{one}/members/{Cal}", """{"position":"coordinator"}""");
        await RemoveAsync(two, Ann);
        await AddedAsync(two, Dee, "coordinator");

        Assert.That(People((await GroupsAsync()).Single()), Is.EqualTo(Of("Tm Ann|1", "Tm Cal|1", "Tm Dee|1")));
        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(written));
    }

    [Test]
    public async Task TC_R46_01_each_kind_of_change_to_a_group_is_kept_with_old_new_who_and_when_and_closing_leaves_the_teams()
    {
        var one = await TeamAsync("One");
        var two = await TeamAsync("Two");
        await AddedAsync(one, Cal);
        var group = await GroupAsync("First", 1, one);
        await PatchAsync($"{Groups}/{group}", $$"""{"name":"Second","team_ids":[{{two}}]}""");
        await LeadAsync(group, Ann);
        await LeadAsync(group, null);
        await LeadAsync(group, Dee);

        var reply = await CloseGroupAsync(group);

        Assert.That(reply.Body, Is.EqualTo("""{"closed":true}"""));
        var rows = await TestDatabase.ScalarAsync<string>(
            "select string_agg(group_id || '|' || coalesce(team_id::text, '-') || '|' || coalesce(token::text, '-') || '|' || change::text || '|' || coalesce(old_value::text, '-') || '|' || coalesce(new_value::text, '-'), ';' order by id) from access.team_group_changes",
            TestDatabase.OwnerConnection);
        Assert.That(rows.Split(';'), Is.EqualTo(Of(
            $"{group}|-|-|created|-|First", $"{group}|{one}|-|team_added|-|-", $"{group}|-|-|renamed|First|Second", $"{group}|{two}|-|team_added|-|-",
            $"{group}|{one}|-|team_removed|-|-", $"{group}|-|{Ann}|lead_set|-|-", $"{group}|-|{Ann}|lead_removed|-|-", $"{group}|-|{Dee}|lead_set|-|-",
            $"{group}|-|-|closed|-|-")));
        var by = await UserIdAsync(Super);
        Assert.That(await CountAsync("access.team_group_changes", $"changed_by = {by} and changed_at > now() - interval '5 minutes'"), Is.EqualTo(9));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_group_changed'"), Is.EqualTo(9));
        var payload = JsonNode.Parse(await TestDatabase.ScalarAsync<string>(
            "select payload::text from platform.outbox where event_type = 'access.team_group_changed' and payload->>'change' = 'lead_set' limit 1", TestDatabase.OwnerConnection))!.AsObject();
        Assert.That(payload.Select(p => p.Key), Is.EquivalentTo(Of("groupId", "change", "by")));
        Assert.That(await CountAsync("access.team_group_teams", "ended_at is null"), Is.Zero);
        Assert.That(await CountAsync("access.team_groups", $"closed_by = {by} and closed_at is not null"), Is.EqualTo(1));
        Assert.That(await GroupsAsync(), Is.Empty);
        Assert.That(await NamesAsync(), Is.EqualTo(Of("One", "Two")));
        Assert.That(Members((await ListAsync())[0]), Is.EqualTo(Of("member:Tm Cal")));
    }

    [Test]
    public async Task TC_R46_01_a_refused_change_or_one_that_changes_nothing_writes_none()
    {
        var team = await TeamAsync("Team");
        var group = await GroupAsync("Still", 1, team);
        var closed = await GroupAsync("Shut");
        await CloseGroupAsync(closed);
        var before = await GroupsWrittenAsync();

        Assert.That((await PatchAsync($"{Groups}/{group}", $$"""{"name":" Still ","team_ids":[{{team}}]}""")).Status, Is.EqualTo(HttpStatusCode.OK));
        foreach (var body in Of("{}", """{"name":null}""", """{"team_ids":null}""", """{"gender":2}""", """{"name":"New","team_ids":[999999]}"""))
        {
            Refused(await PatchAsync($"{Groups}/{group}", body), HttpStatusCode.UnprocessableEntity);
        }

        foreach (var (method, path, json) in GroupRoutes(closed)[1..])
        {
            Refused(await kit.SendAsync(Super, method, path, json), HttpStatusCode.Conflict, GroupClosed);
        }

        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(before));
        Assert.That(await CountAsync("access.team_groups", "name = 'Still'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R47_01_a_coordinator_a_stand_in_and_the_lead_read_the_group_and_a_plain_member_does_not()
    {
        var one = await TeamAsync("One");
        await AddedAsync(one, Ann, "coordinator");
        await AddedAsync(one, Cal, "member");
        await AddedAsync(one, Dee, "member");
        await StandInAsync(one, Ann, Cal);
        var group = await GroupAsync("Mine", 1, one);
        Assert.That((await LeadAsync(group, Bea)).Status, Is.EqualTo(HttpStatusCode.OK));
        var shut = await GroupAsync("Shut", 1, one);
        await CloseGroupAsync(shut);

        var coordinator = await GetAsync("/me/teams", Ann);
        var standIn = await GetAsync("/me/teams", Cal);

        Assert.That(coordinator.Json!["groups"]!.ToJsonString(), Is.EqualTo($$"""[{"id":{{group}},"name":"Mine","gender":1,"teams":[{"name":"One"}],"people":[{"name":"Tm Bea","lead":true,"for":[]},{"name":"Tm Cal","lead":false,"for":["Tm Ann"]}],"you_lead":false,"can_schedule":false}]"""));
        Assert.That(standIn.Json!["groups"]!.ToJsonString(), Is.EqualTo($$"""[{"id":{{group}},"name":"Mine","gender":1,"teams":[{"name":"One"}],"people":[{"name":"Tm Bea","lead":true,"for":[]},{"name":"Tm Ann","lead":false,"for":[]}],"you_lead":false,"can_schedule":false}]"""));
        Assert.That((await GetAsync("/me/teams", Dee)).Json!["groups"]!.AsArray(), Is.Empty);
        foreach (var body in new[] { coordinator.Body, standIn.Body })
        {
            Assert.That(body, Does.Not.Contain("93001").And.Not.Contain("\"token\""), "no member number");
        }
    }

    [Test]
    public async Task TC_R44_01_coordinators_stand_ins_and_the_lead_are_each_among_the_people_once()
    {
        var one = await TeamAsync("One");
        var two = await TeamAsync("Two");
        foreach (var team in new[] { one, two })
        {
            await AddedAsync(team, Ann, "coordinator");
            await AddedAsync(team, Cal, "coordinator");
            await AddedAsync(team, Dee);
        }

        await StandInAsync(one, Ann, Dee);
        await StandInAsync(two, Cal, Dee);
        var group = await GroupAsync("G", 1, one, two);
        await LeadAsync(group, Dee);
        var written = await GroupsWrittenAsync();

        Assert.That((await GroupsAsync()).Single()["people"]!.ToJsonString(), Is.EqualTo(
            $$"""[{"token":{{Dee}},"name":"Tm Dee","lead":true,"coordinates":[],"stands_in":[{"team_id":{{one}},"for":"Tm Ann"},{"team_id":{{two}},"for":"Tm Cal"}]},{"token":{{Ann}},"name":"Tm Ann","lead":false,"coordinates":[{{one}},{{two}}],"stands_in":[]},{"token":{{Cal}},"name":"Tm Cal","lead":false,"coordinates":[{{one}},{{two}}],"stands_in":[]}]"""));
        await PostAsync($"{Teams}/{one}/members/{Ann}/stand-in/remove");
        Assert.That((await GroupsAsync()).Single()["people"]![0]!["stands_in"]!.AsArray(), Has.Count.EqualTo(1));
        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(written), "no write to the group");
    }

    private Task<MembershipTestKit.Reply> LeadAsync(int group, int? token, int caller = Super) =>
        PatchAsync($"{Groups}/{group}", new JsonObject { ["lead_token"] = token }.ToJsonString(), caller);

    private static List<string> Leads(JsonNode group) => [.. group["people"]!.AsArray().Select(p => (bool)p!["lead"]! ? $"{p["name"]}*" : (string)p["name"]!)];

    private static async Task<List<string>> GroupChangesAsync(string changes) =>
    [
        .. (await TestDatabase.ScalarAsync<string>(
            $"select coalesce(string_agg(change::text || '|' || coalesce(token::text, '-') || '|' || coalesce(old_value::text, '-') || '|' || coalesce(new_value::text, '-'), ';' order by id), '') from access.team_group_changes where change in ({changes})",
            TestDatabase.OwnerConnection)).Split(';', StringSplitOptions.RemoveEmptyEntries),
    ];

    [Test]
    public async Task TC_R49_01_a_lead_is_set_changed_and_cleared_recorded_and_shown_first_once()
    {
        var team = await TeamAsync("Team");
        await AddedAsync(team, Ann, "coordinator");
        await AddedAsync(team, Cal, "coordinator");
        var group = await GroupAsync("G", 1, team);
        var permissions = (await GetAsync("/me/permissions", Cal)).Json!["permissions"]!.ToJsonString();

        var set = await LeadAsync(group, Cal);
        Assert.That(set.Status, Is.EqualTo(HttpStatusCode.OK), set.Body);
        Assert.That(Leads(set.Json!["group"]!), Is.EqualTo(Of("Tm Cal*", "Tm Ann")), "first, and once when also a coordinator");
        Assert.That((await GetAsync("/me/permissions", Cal)).Json!["permissions"]!.ToJsonString(), Is.EqualTo(permissions), "a lead gains no right");
        Refused(await GetAsync(Teams, Cal), HttpStatusCode.Forbidden, NoRight);

        var changed = await LeadAsync(group, Bea);
        Assert.That(Leads(changed.Json!["group"]!), Is.EqualTo(Of("Tm Bea*", "Tm Ann", "Tm Cal")), "a lead who coordinates nothing");
        var mine = (await GetAsync("/me/teams", Bea)).Json!["groups"]!.AsArray().Single()!;
        Assert.That((bool)mine["you_lead"]!, Is.True);
        Assert.That((await GetAsync("/me/teams", Ann)).Json!["groups"]![0]!["people"]!.ToJsonString(), Is.EqualTo("""[{"name":"Tm Bea","lead":true,"for":[]},{"name":"Tm Cal","lead":false,"for":[]}]"""));
        var written = await GroupsWrittenAsync();
        Assert.That((await LeadAsync(group, Bea)).Status, Is.EqualTo(HttpStatusCode.OK));
        Refused(await LeadAsync(group, 0), HttpStatusCode.UnprocessableEntity, "The guest number is shared and cannot be in a team.");
        Refused(await LeadAsync(group, -1), HttpStatusCode.UnprocessableEntity);
        Refused(await PatchAsync($"{Groups}/{group}", """{"lead_token":"930012"}"""), HttpStatusCode.UnprocessableEntity);
        Refused(await PatchAsync($"{Groups}/{group}", """{"name":"New","lead_token":930999}"""), HttpStatusCode.NotFound, "Member not found");
        Refused(await LeadAsync(group, Ann, HrLadies), HttpStatusCode.NotFound, GroupNotFound);
        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(written));

        var cleared = await LeadAsync(group, null);

        Assert.That(Leads(cleared.Json!["group"]!), Is.EqualTo(Of("Tm Ann", "Tm Cal")));
        Assert.That((await GetAsync("/me/teams", Bea)).Json!["groups"]!.AsArray(), Is.Empty);
        Assert.That(await GroupChangesAsync("'lead_set', 'lead_removed'"), Is.EqualTo(Of(
            $"lead_set|{Cal}|-|-", $"lead_removed|{Cal}|-|-", $"lead_set|{Bea}|-|-", $"lead_removed|{Bea}|-|-")));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_group_changed' and payload->>'change' like 'lead%'"), Is.EqualTo(4));
    }

    [Test]
    public async Task TC_R49_01_naming_the_lead_waits_for_their_lock_without_holding_the_groups_row_so_a_deletion_cannot_deadlock()
    {
        var group = await GroupAsync("Race");
        Assert.That((await LeadAsync(group, Ann)).Status, Is.EqualTo(HttpStatusCode.OK));
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var deletion = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand($"select pg_advisory_xact_lock(6001, {Bea})", connection, deletion))
        {
            await hold.ExecuteNonQueryAsync();
        }

        var add = PatchAsync($"{Groups}/{group}", $$"""{"name":"Renamed","lead_token":{{Bea}}}""");
        await Assert.ThatAsync(() => add.WaitAsync(TimeSpan.FromSeconds(1.5)), Throws.InstanceOf<TimeoutException>());
        await using (var clear = new NpgsqlCommand($"set local lock_timeout = '1s'; update access.team_groups set lead_token = null where lead_token = {Ann}", connection, deletion))
        {
            Assert.That(await clear.ExecuteNonQueryAsync(), Is.EqualTo(1));
        }

        await deletion.CommitAsync();
        Assert.That((await add).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task TC_R49_01_naming_the_lead_with_a_change_of_teams_takes_the_teams_rows_before_their_lock(bool adding)
    {
        var team = await TeamAsync("Team");
        var group = adding ? await GroupAsync("Race") : await GroupAsync("Race", 1, team);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var write = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand($"select id from access.teams where id = {team} for update", connection, write))
        {
            await hold.ExecuteNonQueryAsync();
        }

        var patch = PatchAsync($"{Groups}/{group}", $$"""{"team_ids":[{{(adding ? team : null)}}],"lead_token":{{Bea}}}""");
        await Assert.ThatAsync(() => patch.WaitAsync(TimeSpan.FromSeconds(1.5)), Throws.InstanceOf<TimeoutException>());
        await using (var member = new NpgsqlCommand($"set local lock_timeout = '1s'; select pg_advisory_xact_lock(6001, {Bea})", connection, write))
        {
            await member.ExecuteNonQueryAsync();
        }

        await write.CommitAsync();
        var reply = await patch;
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [TestCase(HrGents, 1, 2)]
    [TestCase(HrLadies, 2, 1)]
    public async Task TC_R48_01_the_other_sides_group_is_absent_answers_like_an_unknown_one_and_cannot_be_made(int holder, int mine, int theirs)
    {
        await GroupAsync("Own side", mine);
        var other = await GroupAsync("Other side", theirs);
        await LeadAsync(other, Ann);
        var closed = await GroupAsync("Other closed", theirs);
        await CloseGroupAsync(closed);
        var before = await GroupsWrittenAsync();

        Assert.That((await GroupsAsync(holder)).Select(g => (string)g["name"]!), Is.EqualTo(Of("Own side")));
        foreach (var hidden in new[] { other, closed })
        {
            var routes = GroupRoutes(hidden);
            var unknown = GroupRoutes(999999);
            for (var index = 1; index < routes.Length; index++)
            {
                var reply = await kit.SendAsync(holder, routes[index].Method, routes[index].Path, routes[index].Json);
                var reference = await kit.SendAsync(holder, unknown[index].Method, unknown[index].Path, unknown[index].Json);

                Refused(reply, HttpStatusCode.NotFound, GroupNotFound);
                Assert.That(reply.Body, Is.EqualTo(reference.Body), routes[index].Path);
            }
        }

        Refused(await CreateGroupAsync("T", theirs, [], holder), HttpStatusCode.Forbidden, NotThatSide);
        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R48_01_without_the_right_every_group_route_is_403_and_signed_out_401()
    {
        var team = await TeamAsync("Mine");
        await AddedAsync(team, Ann, "coordinator");
        var group = await GroupAsync("Mine", 1, team);
        var before = await GroupsWrittenAsync();

        foreach (var (method, path, json) in GroupRoutes(group))
        {
            Refused(await kit.SendAsync(Ann, method, path, json), HttpStatusCode.Forbidden, NoRight);
            Assert.That((await kit.SendUnsignedAsync(method, path, json)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}");
        }

        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R41_01_every_group_route_answers_with_a_pool_of_one_connection()
    {
        using var one = new MembershipTestKit(services => services.AddSingleton<NpgsqlDataSource>(provider =>
        {
            var connection = new NpgsqlConnectionStringBuilder(provider.GetRequiredService<DbSettings>().ConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 5, CommandTimeout = 5 };
            return new NpgsqlSlimDataSourceBuilder(connection.ConnectionString).EnableArrays().EnableTransportSecurity().Build();
        }));
        var group = await GroupAsync("Pool", 1, await TeamAsync("Pool"));

        foreach (var index in new[] { 0, 1, 2 })
        {
            var route = GroupRoutes(group)[index];
            var reply = await one.SendAsync(Super, route.Method, route.Path, route.Json);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), route.Path + " " + reply.Body);
        }

        Assert.That((await one.SendAsync(Super, HttpMethod.Get, Teams)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await one.SendAsync(Ann, HttpMethod.Get, "/me/teams")).Status, Is.EqualTo(HttpStatusCode.OK));
    }
}
