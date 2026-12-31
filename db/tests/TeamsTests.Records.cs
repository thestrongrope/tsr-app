using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>What is kept of a change, closing a team, account deletion and the locks (TEAM R13, R18, R40).</summary>
public sealed partial class TeamsTests
{
    private static async Task<List<string>> ChangesAsync()
    {
        var rows = await TestDatabase.ScalarAsync<string>(
            "select coalesce(string_agg(team_id || '|' || coalesce(token::text, '-') || '|' || change::text || '|' || coalesce(old_value::text, '-') || '|' || coalesce(new_value::text, '-'), ';' order by id), '') from access.team_changes",
            TestDatabase.OwnerConnection);
        return [.. rows.Split(';', StringSplitOptions.RemoveEmptyEntries)];
    }

    [Test]
    public async Task TC_R13_01_each_kind_of_change_is_kept_with_old_new_who_and_when_and_has_one_event()
    {
        var team = await TeamAsync("First");
        await PatchAsync($"{Teams}/{team}", """{"gender":2}""");
        await PatchAsync($"{Teams}/{team}", """{"gender":1}""");
        await PatchAsync($"{Teams}/{team}", """{"name":"Second"}""");
        await AddedAsync(team, Ann);
        await PatchAsync($"{Teams}/{team}/members/{Ann}", """{"position":"coordinator"}""");
        await RemoveAsync(team, Ann);
        await AddedAsync(team, Cal);
        await CloseAsync(team);

        Assert.That(await ChangesAsync(), Is.EqualTo(Of(
            $"{team}|-|created|-|First", $"{team}|-|gender_changed|1|2", $"{team}|-|gender_changed|2|1",
            $"{team}|-|renamed|First|Second", $"{team}|{Ann}|member_added|-|member",
            $"{team}|{Ann}|position_changed|member|coordinator", $"{team}|{Ann}|member_removed|coordinator|-", $"{team}|{Cal}|member_added|-|member",
            $"{team}|{Cal}|member_removed|member|-", $"{team}|-|closed|-|-")));
        var by = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {Super}", TestDatabase.OwnerConnection);
        Assert.That(await CountAsync("access.team_changes", $"changed_by = {by} and changed_at > now() - interval '5 minutes'"), Is.EqualTo(10));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_changed'"), Is.EqualTo(10));
        var payload = JsonNode.Parse(await TestDatabase.ScalarAsync<string>(
            "select payload::text from platform.outbox where event_type = 'access.team_changed' and payload->>'change' = 'position_changed'", TestDatabase.OwnerConnection))!.AsObject();
        Assert.That(payload.Select(p => p.Key), Is.EquivalentTo(Of("teamId", "change", "by")));
        Assert.That((int)payload["by"]!, Is.EqualTo(by));
    }

    [Test]
    public async Task TC_R13_01_a_refused_change_or_one_that_changes_nothing_writes_none()
    {
        var team = await TeamAsync("Still");
        await AddedAsync(team, Ann);
        var before = await WrittenAsync();

        Refused(await PatchAsync($"{Teams}/{team}", """{"name":"New","gender":2}"""), HttpStatusCode.Conflict, SideFixed);
        Assert.That((await PatchAsync($"{Teams}/{team}", """{"name":" Still ","gender":1}""")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await PatchAsync($"{Teams}/{team}/members/{Ann}", """{"position":"member"}""")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        Assert.That(await CountAsync("access.teams", "name = 'Still'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R18_01_closing_ends_every_membership_takes_the_team_out_of_every_group_and_keeps_its_history()
    {
        var team = await TeamAsync("Closing");
        var other = await TeamAsync("Staying");
        var one = await GroupAsync("Group one", 1, team, other);
        var two = await GroupAsync("Group two", 1, team);
        await AddedAsync(team, Ann, "coordinator");
        await AddedAsync(team, Cal);

        var reply = await CloseAsync(team);

        Assert.That(reply.Body, Is.EqualTo("""{"closed":true}"""));
        Assert.That(await CountAsync("access.team_members", "ended_at is not null and ended_by is not null"), Is.EqualTo(2));
        Assert.That(await NamesAsync(), Is.EqualTo(Of("Staying")));
        Assert.That((await GroupsAsync()).Select(g => $"{g["name"]}|{string.Join(',', g["teams"]!.AsArray().Select(t => (string)t!["name"]!))}|{g["people"]!.AsArray().Count}"),
            Is.EqualTo(Of("Group one|Staying|0", "Group two||0")));
        Assert.That(await CountAsync("access.team_group_teams", $"team_id = {team} and ended_at is not null and ended_by is not null"), Is.EqualTo(2));
        Assert.That(await CountAsync("access.team_group_changes", $"team_id = {team} and change = 'team_removed' and group_id in ({one}, {two})"), Is.EqualTo(2));
        Assert.That((await GetAsync("/me/teams", Ann)).Body, Is.EqualTo("""{"teams":[],"groups":[]}"""));
        Assert.That((await GetAsync($"{Teams}/people/{Ann}")).Json!["history"]!.AsArray(), Has.Count.EqualTo(1));
        Assert.That(await CountAsync("access.team_changes", $"team_id = {team}"), Is.EqualTo(6));
        var before = await WrittenAsync();
        foreach (var index in new[] { 2, 3, 6, 7, 8, 9, 10 })
        {
            var route = AdminRoutes(team, Ann)[index];
            Refused(await kit.SendAsync(Super, route.Method, route.Path, route.Json), HttpStatusCode.Conflict, Closed);
        }

        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R40_01_a_completed_account_deletion_leaves_no_membership_or_change_about_the_member_and_the_team_stands()
    {
        var team = await TeamAsync("Stays");
        var past = await TeamAsync("Also stays", 2);
        await AddedAsync(team, Ann, "coordinator");
        await AddedAsync(past, Ann);
        await RemoveAsync(past, Ann);
        await AddedAsync(team, Cal);
        var group = await GroupAsync("Group", 1, team);
        await PatchAsync($"{Groups}/{group}", $$"""{"lead_token":{{Ann}}}""");
        var request = await TestDeletionKit.AddRequestAsync(Ann);

        var reply = await PostAsync($"/admin/deletion-requests/{request}/complete");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("access.team_members", $"token = {Ann}"), Is.Zero);
        Assert.That(await CountAsync("access.team_changes", $"token = {Ann}"), Is.Zero);
        Assert.That(await CountAsync("access.team_members", $"token = {Cal}"), Is.EqualTo(1));
        Assert.That(await CountAsync("access.team_group_changes", $"token = {Ann}"), Is.Zero);
        Assert.That((await GroupsAsync())[0]["people"]!.AsArray(), Is.Empty);
        Assert.That(await CountAsync("access.team_groups", "lead_token is not null"), Is.Zero);
        Assert.That(await NamesAsync(), Is.EqualTo(Of("Stays", "Also stays")));
        Refused(await AddAsync(team, Ann), HttpStatusCode.NotFound, "Member not found");
        Refused(await GetAsync($"{Teams}/people/{Ann}"), HttpStatusCode.NotFound, "Member not found");
        Assert.That(await SearchAsync(Ann.ToString(System.Globalization.CultureInfo.InvariantCulture)), Is.Empty);
    }

    [Test]
    public async Task TC_R40_01_a_deletion_waits_for_the_members_lock_before_it_changes_any_of_their_rows()
    {
        var request = await TestDeletionKit.AddRequestAsync(Ann);
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var link = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand($"select pg_advisory_xact_lock(6001, {Ann})", connection, link))
        {
            await hold.ExecuteNonQueryAsync();
        }

        var completion = PostAsync($"/admin/deletion-requests/{request}/complete");
        await Assert.ThatAsync(() => completion.WaitAsync(TimeSpan.FromSeconds(1.5)), Throws.InstanceOf<TimeoutException>());
        await using (var row = new NpgsqlCommand($"select 1 from membership.member_profiles p join identity.users u on u.id = p.user_id where u.token = {Ann} for update of p nowait", connection, link))
        {
            Assert.That(await row.ExecuteScalarAsync(), Is.EqualTo(1), "the link can still lock the member's rows");
        }

        await link.CommitAsync();
        Assert.That((await completion).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_R40_01_adding_waits_for_a_deletion_holding_the_members_lock_and_then_does_not_find_them()
    {
        var team = await TeamAsync("Race");
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var writer = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand(
            $"select pg_advisory_xact_lock(6001, {Ann}); insert into identity.account_deletion_requests (id, token, status, requested_at) values (9309001, {Ann}, 'completed', now())",
            connection,
            writer))
        {
            await command.ExecuteNonQueryAsync();
        }

        var add = AddAsync(team, Ann);
        await Assert.ThatAsync(() => add.WaitAsync(TimeSpan.FromSeconds(1.5)), Throws.InstanceOf<TimeoutException>());
        await writer.CommitAsync();

        Refused(await add, HttpStatusCode.NotFound, "Member not found");
        Assert.That(await CountAsync("access.team_members"), Is.Zero);
    }

    [Test]
    public async Task TC_R1_01_every_team_route_answers_with_a_pool_of_one_connection()
    {
        using var one = new MembershipTestKit(services => services.AddSingleton<NpgsqlDataSource>(provider =>
        {
            var connection = new NpgsqlConnectionStringBuilder(provider.GetRequiredService<DbSettings>().ConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 5, CommandTimeout = 5 };
            return new NpgsqlSlimDataSourceBuilder(connection.ConnectionString).EnableArrays().EnableTransportSecurity().Build();
        }));
        var team = await TeamAsync("Pool");

        foreach (var index in new[] { 0, 1, 2, 4, 6, 7, 5, 8, 3 })
        {
            var route = AdminRoutes(team, Ann)[index];
            var reply = await one.SendAsync(Super, route.Method, route.Path, route.Json);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), route.Path + " " + reply.Body);
        }

        Assert.That((await one.SendAsync(Ann, HttpMethod.Get, "/me/teams")).Status, Is.EqualTo(HttpStatusCode.OK));
    }
}
