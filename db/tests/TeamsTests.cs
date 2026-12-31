using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Identity.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Teams, release 1 (issue 200): HR defines teams and their members, and a member reads their own. Each test names its case of the plan's verification table (TC-...).
/// Synthetic people 930001 and up, emails on .invalid. Gender 1 is gents, 2 ladies. The files: this one (the world, defining and filling), .Reach, .People .Records, .Groups and .StandIns.
/// </summary>
public sealed partial class TeamsTests
{
    private const string Teams = "/admin/teams";
    private const string NoRight = "You cannot manage teams";
    private const string NotThatSide = "You cannot manage teams on that side";
    private const string NotFound = "Team not found";
    private const string Closed = "This team is closed";
    private const string AlreadyIn = "They are already in this team.";
    private const string SideFixed = "The side cannot change once the team has had members";

    private const int Super = 930001;
    private const int HrGents = 930002;
    private const int HrLadies = 930003;
    private const int Plain = 930004;
    private const int Ann = 930011;
    private const int Bea = 930012;
    private const int Cal = 930013;
    private const int Dee = 930014;

    private static readonly string[] Positions = ["coordinator", "data_administrator", "member"];

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services => services.AddSingleton<IFirebaseAccounts>(new FakeFirebase()));

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.teams, access.team_members, access.team_changes, access.team_groups, access.team_group_teams, access.team_group_changes, access.user_permissions, access.class_access_rule_conditions, access.class_access_rules, "
            + "platform.outbox, classes.class_students, classes.classes restart identity cascade");
        var super = await MembershipTestKit.AddMemberAsync(Super, "Tm Super", "1");
        var gents = await MembershipTestKit.AddMemberAsync(HrGents, "Tm Hr Gents", "1");
        var ladies = await MembershipTestKit.AddMemberAsync(HrLadies, "Tm Hr Ladies", "2");
        await MembershipTestKit.AddMemberAsync(Plain, "Tm Plain", "1");
        await MembershipTestKit.AddMemberAsync(Ann, "Tm Ann", "1");
        await MembershipTestKit.AddMemberAsync(Bea, "Tm Bea", "2");
        await MembershipTestKit.AddMemberAsync(Cal, "Tm Cal", "1");
        await MembershipTestKit.AddMemberAsync(Dee, "Tm Dee", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({super}, 1); "
            + "insert into access.user_permissions (user_id, permission, granted_by, reason) values "
            + $"({gents}, 'teams:manage:gents', {super}, 't'), ({ladies}, 'teams:manage:ladies', {super}, 't')");
    }

    private Task<MembershipTestKit.Reply> GetAsync(string path, int caller = Super) => kit.SendAsync(caller, HttpMethod.Get, path);

    private Task<MembershipTestKit.Reply> PostAsync(string path, string json = "{}", int caller = Super) => kit.SendAsync(caller, HttpMethod.Post, path, json);

    private Task<MembershipTestKit.Reply> PatchAsync(string path, string json, int caller = Super) => kit.SendAsync(caller, HttpMethod.Patch, path, json);

    private Task<MembershipTestKit.Reply> CreateAsync(string name, int gender, int caller = Super) =>
        PostAsync(Teams, new JsonObject { ["name"] = name, ["gender"] = gender }.ToJsonString(), caller);

    private async Task<int> TeamAsync(string name, int gender = 1)
    {
        var reply = await CreateAsync(name, gender);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return (int)reply.Json!["team"]!["id"]!;
    }

    private Task<MembershipTestKit.Reply> AddAsync(int team, int token, string position = "member", int caller = Super) =>
        PostAsync($"{Teams}/{team}/members", $$"""{"token":{{token}},"position":"{{position}}"}""", caller);

    private async Task AddedAsync(int team, int token, string position = "member")
    {
        var reply = await AddAsync(team, token, position);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    private Task<MembershipTestKit.Reply> RemoveAsync(int team, int token, int caller = Super) => PostAsync($"{Teams}/{team}/members/{token}/remove", "{}", caller);

    private Task<MembershipTestKit.Reply> CloseAsync(int team, int caller = Super) => PostAsync($"{Teams}/{team}/close", "{}", caller);

    private async Task<List<JsonNode>> ListAsync(int caller = Super)
    {
        var reply = await GetAsync(Teams, caller);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return [.. reply.Json!["teams"]!.AsArray().Select(t => t!)];
    }

    private async Task<List<string>> NamesAsync(int caller = Super) => [.. (await ListAsync(caller)).Select(t => (string)t["name"]!)];

    private static List<string> Members(JsonNode team) =>
        [.. team["members"]!.AsArray().Select(m => $"{m!["position"]}:{m["name"]}")];

    private static Task<long> CountAsync(string table, string where = "true") => MembershipTestKit.CountAsync(table, where);

    private static async Task<(long Teams, long Members, long Changes, long Events)> WrittenAsync() =>
        (await CountAsync("access.teams"), await CountAsync("access.team_members"), await CountAsync("access.team_changes"),
            await CountAsync("platform.outbox", "event_type = 'access.team_changed'"));

    private static void Refused(MembershipTestKit.Reply reply, HttpStatusCode status, string? detail = null)
    {
        Assert.That(reply.Status, Is.EqualTo(status), reply.Body);
        Assert.That(reply.Detail, detail is null ? Is.Not.Empty : Is.EqualTo(detail), reply.Body);
    }

    private static string[] Of(params string[] values) => values;

    [Test]
    public async Task TC_R1_01_a_team_is_listed_with_its_name_and_gender()
    {
        var team = await TeamAsync("  Outer  ");

        var list = await GetAsync(Teams);

        Assert.That(list.Body, Is.EqualTo($$"""{"genders":[1,2],"teams":[{"id":{{team}},"name":"Outer","gender":1,"has_had_members":false,"members":[]}],"groups":[]}"""));
    }

    [TestCase("""{"name":"   ","gender":1}""")]
    [TestCase("""{"name":"a\u0000b","gender":1}""")]
    [TestCase("""{"name":5,"gender":1}""")]
    [TestCase("""{"gender":1}""")]
    [TestCase("""{"name":"T","gender":3}""")]
    [TestCase("""{"name":"T","gender":"1"}""")]
    [TestCase("""{"name":"T"}""")]
    public async Task TC_R1_02_a_bad_new_team_is_422_and_nothing_is_written(string body)
    {
        var before = await WrittenAsync();

        var reply = await PostAsync(Teams, body);

        Refused(reply, HttpStatusCode.UnprocessableEntity);
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R1_02_a_name_of_100_code_points_is_saved_and_101_is_422()
    {
        Assert.That((await CreateAsync(string.Concat(Enumerable.Repeat("\U0001F4D6", 100)), 1)).Status, Is.EqualTo(HttpStatusCode.OK));
        Refused(await CreateAsync(new string('a', 101), 1), HttpStatusCode.UnprocessableEntity);
    }

    [Test]
    public async Task TC_R1_02_a_change_that_names_nothing_to_change_is_422_and_nothing_is_written()
    {
        var team = await TeamAsync("Top");
        var before = await WrittenAsync();

        foreach (var body in Of("{}", """{"name":null}""", """{"gender":null}""", """{"parent_id":1}"""))
        {
            Refused(await PatchAsync($"{Teams}/{team}", body), HttpStatusCode.UnprocessableEntity);
        }

        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R2_01_the_gender_changes_until_the_team_has_had_a_member()
    {
        var team = await TeamAsync("Side");

        var changed = await PatchAsync($"{Teams}/{team}", """{"gender":2}""");
        Assert.That(changed.Status, Is.EqualTo(HttpStatusCode.OK), changed.Body);
        Assert.That((int)changed.Json!["team"]!["gender"]!, Is.EqualTo(2));

        await AddedAsync(team, Ann);
        await RemoveAsync(team, Ann);
        Refused(await PatchAsync($"{Teams}/{team}", """{"gender":1}"""), HttpStatusCode.Conflict, SideFixed);
        Assert.That((bool)(await ListAsync())[0]["has_had_members"]!, Is.True);
        Assert.That(await CountAsync("access.teams", "gender = 2"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_R2_01_the_gender_does_not_change_while_the_team_is_in_a_group()
    {
        var team = await TeamAsync("Grouped");
        var group = await GroupAsync("Holds", 1, team);
        var before = await GroupsWrittenAsync();

        Refused(await PatchAsync($"{Teams}/{team}", """{"gender":2}"""), HttpStatusCode.UnprocessableEntity, "The side cannot change while the team is in a group.");
        Assert.That(await GroupsWrittenAsync(), Is.EqualTo(before));
        await PatchAsync($"{Groups}/{group}", """{"team_ids":[]}""");
        Assert.That((await PatchAsync($"{Teams}/{team}", """{"gender":2}""")).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("coordinator")]
    [TestCase("data_administrator")]
    [TestCase("member")]
    public async Task TC_R3_01_each_of_the_three_positions_is_shown(string position)
    {
        var team = await TeamAsync("Positions");

        var reply = await AddAsync(team, Ann, position);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(Members(reply.Json!["team"]!), Is.EqualTo(Of(position + ":Tm Ann")));
        Assert.That((int)reply.Json["team"]!["members"]![0]!["token"]!, Is.EqualTo(Ann));
    }

    [Test]
    public async Task TC_R3_01_members_are_listed_coordinators_first_then_by_name_and_an_unknown_position_is_422()
    {
        var team = await TeamAsync("Order");
        await AddedAsync(team, Dee, "member");
        await AddedAsync(team, Cal, "data_administrator");
        await AddedAsync(team, Bea, "member");
        await AddedAsync(team, Ann, "coordinator");
        var before = await WrittenAsync();

        Refused(await AddAsync(team, Plain, "chair"), HttpStatusCode.UnprocessableEntity);
        Refused(await PatchAsync($"{Teams}/{team}/members/{Ann}", """{"position":"chair"}"""), HttpStatusCode.UnprocessableEntity);
        Refused(await PostAsync($"{Teams}/{team}/members", $$"""{"token":"{{Plain}}","position":"member"}"""), HttpStatusCode.UnprocessableEntity);
        Refused(await AddAsync(team, 930999), HttpStatusCode.NotFound, "Member not found");
        Refused(await PatchAsync($"{Teams}/{team}/members/{Plain}", """{"position":"member"}"""), HttpStatusCode.NotFound, "They are not in this team");
        Refused(await RemoveAsync(team, Plain), HttpStatusCode.NotFound, "They are not in this team");
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
        Assert.That(Members((await ListAsync())[0]), Is.EqualTo(Of("coordinator:Tm Ann", "data_administrator:Tm Cal", "member:Tm Bea", "member:Tm Dee")));
    }

    [Test]
    public async Task TC_R4_01_one_person_holds_positions_in_a_gents_and_a_ladies_team()
    {
        var gents = await TeamAsync("Gents team", 1);
        var ladies = await TeamAsync("Ladies team", 2);
        await AddedAsync(gents, Ann, "coordinator");
        await AddedAsync(ladies, Ann, "member");

        var list = await ListAsync();

        Assert.That(Members(list[0]), Is.EqualTo(Of("coordinator:Tm Ann")));
        Assert.That(Members(list[1]), Is.EqualTo(Of("member:Tm Ann")));
    }

    [Test]
    public async Task TC_R5_01_a_removed_membership_has_an_end_and_adding_again_makes_a_second_row()
    {
        var team = await TeamAsync("Rows");
        await AddedAsync(team, Ann);

        var removed = await RemoveAsync(team, Ann);

        Assert.That(removed.Status, Is.EqualTo(HttpStatusCode.OK), removed.Body);
        Assert.That(removed.Json!["team"]!["members"]!.AsArray(), Is.Empty);
        var by = await TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {Super}", TestDatabase.OwnerConnection);
        Assert.That(await CountAsync("access.team_members", $"token = {Ann} and ended_by = {by} and ended_at > now() - interval '5 minutes' and added_by = {by}"), Is.EqualTo(1));
        await AddedAsync(team, Ann, "coordinator");
        Assert.That(await CountAsync("access.team_members", $"token = {Ann}"), Is.EqualTo(2));
    }

    [Test]
    public async Task TC_R17_01_a_person_is_added_once_also_by_two_requests_at_once_and_token_0_is_422()
    {
        var team = await TeamAsync("Once");

        var both = await Task.WhenAll(AddAsync(team, Ann), AddAsync(team, Ann, "coordinator"));

        Assert.That(both.Select(r => r.Status), Is.EquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }), both[0].Body + both[1].Body);
        Refused(await AddAsync(team, Ann), HttpStatusCode.Conflict, AlreadyIn);
        Refused(await AddAsync(team, 0), HttpStatusCode.UnprocessableEntity, "The guest number is shared and cannot be in a team.");
        Refused(await AddAsync(team, -1), HttpStatusCode.UnprocessableEntity);
        Assert.That(await CountAsync("access.team_members"), Is.EqualTo(1));
        Assert.That(await CountAsync("access.team_changes", "change = 'member_added'"), Is.EqualTo(1));
    }
}
