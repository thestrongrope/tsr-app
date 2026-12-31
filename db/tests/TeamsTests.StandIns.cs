using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>A coordinator's stand-in in a team (TEAM R50 to R53).</summary>
public sealed partial class TeamsTests
{
    private const string ChooseAMember = "Choose a member of this team who is not a coordinator.";
    private const string OnlyCoordinator = "Only a coordinator of the team can choose a stand-in.";
    private const string NoStandInOfYours = "You have no stand-in in this team.";

    private static string Own(int team) => $"/me/teams/{team}/stand-in";

    private static string Of(int team, int coordinator) => $"{Teams}/{team}/members/{coordinator}/stand-in";

    private Task<MembershipTestKit.Reply> ChooseAsync(int team, int coordinator, int standIn, int caller = Super) =>
        PostAsync(Of(team, coordinator), $$"""{"token":{{standIn}}}""", caller);

    private async Task StandInAsync(int team, int coordinator, int standIn)
    {
        var reply = await ChooseAsync(team, coordinator, standIn);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    private static async Task<int> MemberIdAsync(int team, int token) =>
        await TestDatabase.ScalarAsync<int>($"select id from access.team_members where team_id = {team} and token = {token} order by id desc limit 1", TestDatabase.OwnerConnection);

    private async Task<MembershipTestKit.Reply> ChooseOwnAsync(int team, int standIn, int caller) =>
        await PostAsync(Own(team), $$"""{"member_id":{{await MemberIdAsync(team, standIn)}}}""", caller);

    // team|coordinator|stand-in of the live rows.
    private static async Task<List<string>> LiveAsync() =>
    [
        .. (await TestDatabase.ScalarAsync<string>(
            "select coalesce(string_agg(team_id || '|' || coordinator_token || '|' || token, ';' order by team_id, coordinator_token), '') from access.team_stand_ins where ended_at is null",
            TestDatabase.OwnerConnection)).Split(';', StringSplitOptions.RemoveEmptyEntries),
    ];

    // change|stand-in|coordinator|by of the stand-in changes.
    private static async Task<List<string>> StandInChangesAsync() =>
    [
        .. (await TestDatabase.ScalarAsync<string>(
            "select coalesce(string_agg(c.change::text || '|' || c.token || '|' || c.for_token || '|' || u.token, ';' order by c.id), '') from access.team_changes c join identity.users u on u.id = c.changed_by "
            + "where c.change in ('stand_in_set', 'stand_in_removed') and c.old_value is null and c.new_value is null and c.changed_at > now() - interval '5 minutes'",
            TestDatabase.OwnerConnection)).Split(';', StringSplitOptions.RemoveEmptyEntries),
    ];

    private static async Task<(long Rows, long Live, long Changes, long Events)> StandInsWrittenAsync() =>
        (await CountAsync("access.team_stand_ins"), await CountAsync("access.team_stand_ins", "ended_at is null"), await CountAsync("access.team_changes"),
            await CountAsync("platform.outbox", "event_type = 'access.team_changed'"));

    // Two coordinators (Ann, Cal) and two members (Dee, Plain).
    private async Task<int> CoordinatedAsync(string name = "Stand")
    {
        var team = await TeamAsync(name);
        await AddedAsync(team, Ann, "coordinator");
        await AddedAsync(team, Cal, "coordinator");
        await AddedAsync(team, Dee);
        await AddedAsync(team, Plain, "data_administrator");
        return team;
    }

    private async Task<JsonNode> MineAsync(int caller) => (await GetAsync("/me/teams", caller)).Json!["teams"]!.AsArray().Single()!;

    [Test]
    public async Task TC_R50_01_a_coordinator_sets_changes_and_removes_their_own_stand_in_and_each_is_recorded()
    {
        var team = await CoordinatedAsync();

        var set = await ChooseOwnAsync(team, Dee, Ann);

        Assert.That(set.Status, Is.EqualTo(HttpStatusCode.OK), set.Body);
        Assert.That(set.Body, Is.EqualTo((await GetAsync("/me/teams", Ann)).Body));
        var mine = set.Json!["teams"]![0]!;
        Assert.That((string)mine["my_stand_in"]!, Is.EqualTo("Tm Dee"));
        Assert.That(mine["members"]!.AsArray().Select(m => (int?)m!["member_id"]), Is.EqualTo(new int?[]
        {
            await MemberIdAsync(team, Cal), await MemberIdAsync(team, Plain), await MemberIdAsync(team, Dee),
        }));
        var dee = await MineAsync(Dee);
        Assert.That(dee["you_stand_in_for"]!.ToJsonString(), Is.EqualTo("""["Tm Ann"]"""));
        Assert.That(dee["my_stand_in"], Is.Null);
        Assert.That(dee["members"]!.AsArray().Select(m => (int?)m!["member_id"]), Is.All.Null);
        var events = await CountAsync("platform.outbox", "event_type = 'access.team_changed'");
        Assert.That((await ChooseOwnAsync(team, Dee, Ann)).Status, Is.EqualTo(HttpStatusCode.OK), "the same person again");
        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_changed'"), Is.EqualTo(events));

        var changed = await ChooseOwnAsync(team, Plain, Ann);
        Assert.That((string)changed.Json!["teams"]![0]!["my_stand_in"]!, Is.EqualTo("Tm Plain"));
        var removed = await PostAsync($"{Own(team)}/remove", "{}", Ann);
        Assert.That(removed.Json!["teams"]![0]!["my_stand_in"], Is.Null);
        Refused(await PostAsync($"{Own(team)}/remove", "{}", Ann), HttpStatusCode.NotFound, NoStandInOfYours);
        Assert.That(await LiveAsync(), Is.Empty);
        Assert.That(await CountAsync("access.team_stand_ins", "ended_at is not null and ended_by is not null"), Is.EqualTo(2));
        Assert.That(await StandInChangesAsync(), Is.EqualTo(Of(
            $"stand_in_set|{Dee}|{Ann}|{Ann}", $"stand_in_removed|{Dee}|{Ann}|{Ann}", $"stand_in_set|{Plain}|{Ann}|{Ann}", $"stand_in_removed|{Plain}|{Ann}|{Ann}")));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_changed' and payload->>'change' like 'stand_in%' and payload - 'teamId' - 'change' = '{}'::jsonb"), Is.EqualTo(4));
    }

    [Test]
    public async Task TC_R50_01_the_stand_in_events_of_a_holders_route_name_only_the_team_and_the_change()
    {
        var team = await CoordinatedAsync();

        await ChooseAsync(team, Cal, Dee, HrGents);
        await RemoveAsync(team, Cal);

        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_changed' and payload->>'change' like 'stand_in%'"), Is.EqualTo(2));
        Assert.That(await CountAsync("platform.outbox", "event_type = 'access.team_changed' and payload->>'change' like 'stand_in%' and payload - 'teamId' - 'change' = '{}'::jsonb"), Is.EqualTo(2));
    }

    [Test]
    public async Task TC_R50_01_someone_outside_the_team_is_answered_without_waiting_for_its_row()
    {
        var team = await CoordinatedAsync();
        await using var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using var write = await connection.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand($"select id from access.teams where id = {team} for update", connection, write))
        {
            await hold.ExecuteNonQueryAsync();
        }

        foreach (var (path, json) in new[] { (Own(team), """{"member_id":1}"""), ($"{Own(team)}/remove", "{}") })
        {
            Refused(await PostAsync(path, json, Bea).WaitAsync(TimeSpan.FromSeconds(1.5)), HttpStatusCode.NotFound, NotFound);
        }
    }

    [Test]
    public async Task TC_R50_01_a_holder_chooses_for_any_coordinator_one_of_several_and_one_person_stands_in_for_two()
    {
        var team = await CoordinatedAsync();

        var reply = await ChooseAsync(team, Cal, Dee, HrGents);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["team"]!["members"]!.AsArray().Select(m => $"{m!["name"]}|{m["stand_in"]?.ToJsonString()}"), Is.EqualTo(Of(
            "Tm Ann|", $$"""Tm Cal|{"token":{{Dee}},"name":"Tm Dee"}""", "Tm Plain|", "Tm Dee|")));
        await StandInAsync(team, Ann, Dee);
        Assert.That((await MineAsync(Dee))["you_stand_in_for"]!.ToJsonString(), Is.EqualTo("""["Tm Ann","Tm Cal"]"""));
        var removed = await PostAsync($"{Of(team, Cal)}/remove", "{}", HrGents);
        Assert.That(removed.Status, Is.EqualTo(HttpStatusCode.OK), removed.Body);
        Refused(await PostAsync($"{Of(team, Cal)}/remove", "{}", HrGents), HttpStatusCode.NotFound, "They have no stand-in.");
        Assert.That(await LiveAsync(), Is.EqualTo(Of($"{team}|{Ann}|{Dee}")));
        Assert.That(await StandInChangesAsync(), Is.EqualTo(Of($"stand_in_set|{Dee}|{Cal}|{HrGents}", $"stand_in_set|{Dee}|{Ann}|{Super}", $"stand_in_removed|{Dee}|{Cal}|{HrGents}")));
    }

    [Test]
    public async Task TC_R51_01_only_a_present_member_who_is_not_a_coordinator_is_taken_and_a_refusal_writes_nothing()
    {
        var team = await CoordinatedAsync();
        var other = await CoordinatedAsync("Other");
        await AddedAsync(team, Bea);
        var left = await MemberIdAsync(team, Bea);
        await RemoveAsync(team, Bea);
        var before = await StandInsWrittenAsync();

        foreach (var body in new[]
        {
            "{}", """{"member_id":null}""", """{"member_id":"1"}""", """{"member_id":999999}""", $$"""{"member_id":{{left}}}""",
            $$"""{"member_id":{{await MemberIdAsync(other, Dee)}}}""", $$"""{"member_id":{{await MemberIdAsync(team, Cal)}}}""", $$"""{"member_id":{{await MemberIdAsync(team, Ann)}}}""",
        })
        {
            Refused(await PostAsync(Own(team), body, Ann), HttpStatusCode.UnprocessableEntity, ChooseAMember);
        }

        foreach (var standIn in new[] { Bea, Cal, Ann, 0, -1, 930999 })
        {
            Refused(await ChooseAsync(team, Ann, standIn), HttpStatusCode.UnprocessableEntity, ChooseAMember);
        }

        Refused(await ChooseAsync(team, Bea, Dee), HttpStatusCode.NotFound, "They are not in this team");
        Refused(await PostAsync($"{Of(team, Bea)}/remove"), HttpStatusCode.NotFound, "They are not in this team");
        Refused(await ChooseAsync(team, Plain, Dee), HttpStatusCode.UnprocessableEntity, "They are not a coordinator of this team.");
        Refused(await PostAsync($"{Of(team, Plain)}/remove"), HttpStatusCode.UnprocessableEntity, "They are not a coordinator of this team.");
        Assert.That(await StandInsWrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R51_01_two_choices_at_once_leave_one_live_row()
    {
        var team = await CoordinatedAsync();
        for (var round = 0; round < 5; round++)
        {
            var both = await Task.WhenAll(ChooseAsync(team, Ann, Dee), ChooseAsync(team, Ann, Plain));

            Assert.That(both.Select(r => r.Status), Is.All.EqualTo(HttpStatusCode.OK), both[0].Body + both[1].Body);
            Assert.That(await LiveAsync(), Has.Count.EqualTo(1));
        }
    }

    [TestCase("remove the coordinator")]
    [TestCase("remove the stand-in")]
    [TestCase("the coordinator stops being one")]
    [TestCase("the stand-in becomes one")]
    public async Task TC_R52_01_the_standing_in_ends_with_its_cause_and_the_other_coordinators_stays(string cause)
    {
        var team = await CoordinatedAsync();
        await StandInAsync(team, Ann, Dee);
        await StandInAsync(team, Cal, Plain);

        var reply = cause switch
        {
            "remove the coordinator" => await RemoveAsync(team, Ann, HrGents),
            "remove the stand-in" => await RemoveAsync(team, Dee, HrGents),
            "the coordinator stops being one" => await PatchAsync($"{Teams}/{team}/members/{Ann}", """{"position":"member"}""", HrGents),
            _ => await PatchAsync($"{Teams}/{team}/members/{Dee}", """{"position":"coordinator"}""", HrGents),
        };

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await LiveAsync(), Is.EqualTo(Of($"{team}|{Cal}|{Plain}")));
        Assert.That((await StandInChangesAsync())[^1], Is.EqualTo($"stand_in_removed|{Dee}|{Ann}|{HrGents}"));
        Assert.That(await CountAsync("access.team_stand_ins", "ended_at is not null and ended_by is not null"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R52_01_a_change_between_the_other_two_positions_keeps_the_stand_in_and_closing_the_team_ends_every_one()
    {
        var team = await CoordinatedAsync();
        await StandInAsync(team, Ann, Dee);
        await StandInAsync(team, Cal, Plain);
        await PatchAsync($"{Teams}/{team}/members/{Dee}", """{"position":"data_administrator"}""");
        Assert.That(await LiveAsync(), Has.Count.EqualTo(2));

        await CloseAsync(team);

        Assert.That(await LiveAsync(), Is.Empty);
        Assert.That(await CountAsync("access.team_stand_ins", "ended_at is not null and ended_by is not null"), Is.EqualTo(2));
        Assert.That(await CountAsync("access.team_changes", "change = 'stand_in_removed'"), Is.Zero);
    }

    [Test]
    public async Task TC_R53_01_a_stand_in_gains_no_right_and_only_the_coordinator_or_a_holder_of_that_side_chooses()
    {
        var team = await CoordinatedAsync();
        var elsewhere = await TeamAsync("Elsewhere");
        await AddedAsync(elsewhere, Bea, "coordinator");
        await AddedAsync(elsewhere, Dee);
        await StandInAsync(team, Ann, Dee);
        var permissions = (await GetAsync("/me/permissions", Dee)).Json!["permissions"]!.ToJsonString();
        var before = await StandInsWrittenAsync();
        var choice = $$"""{"member_id":{{await MemberIdAsync(team, Plain)}}}""";

        Refused(await PostAsync(Own(team), choice, Dee), HttpStatusCode.Forbidden, OnlyCoordinator);
        Refused(await PostAsync($"{Own(team)}/remove", "{}", Dee), HttpStatusCode.Forbidden, OnlyCoordinator);
        foreach (var (method, path, json) in AdminRoutes(team, Ann))
        {
            Refused(await kit.SendAsync(Dee, method, path, json), HttpStatusCode.Forbidden, NoRight);
        }

        var unknown = await PostAsync(Own(999999), choice, Bea);
        Refused(unknown, HttpStatusCode.NotFound, NotFound);
        Assert.That((await PostAsync(Own(team), choice, Bea)).Body, Is.EqualTo(unknown.Body), "another team's coordinator");
        Assert.That((await PostAsync($"{Own(team)}/remove", "{}", Bea)).Body, Is.EqualTo(unknown.Body));
        Refused(await PostAsync($"{Own(team)}/remove", "{}", Cal), HttpStatusCode.NotFound, NoStandInOfYours);
        Refused(await ChooseAsync(team, Ann, Plain, HrLadies), HttpStatusCode.NotFound, NotFound);
        Refused(await ChooseAsync(team, Ann, Plain, Cal), HttpStatusCode.Forbidden, NoRight);
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Post, Own(team), choice)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Post, $"{Own(team)}/remove", "{}")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await GetAsync("/me/permissions", Dee)).Json!["permissions"]!.ToJsonString(), Is.EqualTo(permissions));
        Assert.That(await StandInsWrittenAsync(), Is.EqualTo(before));

        await RemoveAsync(team, Cal);
        Assert.That((await PostAsync(Own(team), choice, Cal)).Body, Is.EqualTo(unknown.Body), "a past coordinator");
        await CloseAsync(team);
        Assert.That((await PostAsync(Own(team), choice, Ann)).Body, Is.EqualTo(unknown.Body), "a closed team");
    }

    [TestCase(Ann)]
    [TestCase(Dee)]
    public async Task TC_R40_01_a_deletion_of_either_person_leaves_no_row_about_them_and_the_others_membership_stands(int deleted)
    {
        var team = await CoordinatedAsync();
        await StandInAsync(team, Ann, Dee);
        await StandInAsync(team, Cal, Plain);
        var request = await TestDeletionKit.AddRequestAsync(deleted);

        var reply = await PostAsync($"/admin/deletion-requests/{request}/complete");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("access.team_stand_ins", $"{deleted} in (token, coordinator_token)"), Is.Zero);
        Assert.That(await CountAsync("access.team_changes", $"{deleted} in (token, for_token)"), Is.Zero);
        Assert.That(await CountAsync("access.team_members", $"token = {(deleted == Ann ? Dee : Ann)} and ended_at is null"), Is.EqualTo(1));
        Assert.That(await LiveAsync(), Is.EqualTo(Of($"{team}|{Cal}|{Plain}")));
    }

    [Test]
    public async Task TC_R50_01_every_stand_in_route_answers_with_a_pool_of_one_connection()
    {
        using var one = new MembershipTestKit(services => services.AddSingleton<NpgsqlDataSource>(provider =>
        {
            var connection = new NpgsqlConnectionStringBuilder(provider.GetRequiredService<DbSettings>().ConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 5, CommandTimeout = 5 };
            return new NpgsqlSlimDataSourceBuilder(connection.ConnectionString).EnableArrays().EnableTransportSecurity().Build();
        }));
        var team = await CoordinatedAsync();
        var choice = $$"""{"member_id":{{await MemberIdAsync(team, Dee)}}}""";

        foreach (var (caller, path, json) in new[]
        {
            (Ann, Own(team), choice), (Ann, $"{Own(team)}/remove", "{}"), (Super, Of(team, Ann), $$"""{"token":{{Dee}}}"""), (Super, $"{Of(team, Ann)}/remove", "{}"),
        })
        {
            var reply = await one.SendAsync(caller, HttpMethod.Post, path, json);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), path + " " + reply.Body);
        }
    }
}
