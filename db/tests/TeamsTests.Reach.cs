using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Who may manage which side's teams (TEAM R6, R7, R12, R15).</summary>
public sealed partial class TeamsTests
{
    private static (HttpMethod Method, string Path, string? Json)[] AdminRoutes(int team, int token) =>
    [
        (HttpMethod.Get, Teams, null),
        (HttpMethod.Post, Teams, """{"name":"T","gender":1}"""),
        (HttpMethod.Patch, $"{Teams}/{team}", """{"name":"T"}"""),
        (HttpMethod.Post, $"{Teams}/{team}/close", "{}"),
        (HttpMethod.Get, $"{Teams}/people?q=Tm", null),
        (HttpMethod.Get, $"{Teams}/people/{token}", null),
        (HttpMethod.Post, $"{Teams}/{team}/members", $$"""{"token":{{token}},"position":"member"}"""),
        (HttpMethod.Patch, $"{Teams}/{team}/members/{token}", """{"position":"member"}"""),
        (HttpMethod.Post, $"{Teams}/{team}/members/{token}/remove", "{}"),
    ];

    [Test]
    public async Task TC_R6_01_a_teams_own_coordinator_without_the_right_is_403_on_every_admin_route_and_signed_out_401()
    {
        var team = await TeamAsync("Mine");
        await AddedAsync(team, Ann, "coordinator");
        var before = await WrittenAsync();

        foreach (var (method, path, json) in AdminRoutes(team, Ann))
        {
            Refused(await kit.SendAsync(Ann, method, path, json), HttpStatusCode.Forbidden, NoRight);
            Assert.That((await kit.SendUnsignedAsync(method, path, json)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {path}");
        }

        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, "/me/teams")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [TestCase(HrGents, 1, 2)]
    [TestCase(HrLadies, 2, 1)]
    public async Task TC_R7_01_the_other_sides_team_is_absent_from_the_list_answers_like_an_unknown_one_and_cannot_be_created(int holder, int mine, int theirs)
    {
        var own = await TeamAsync("Own side", mine);
        var other = await TeamAsync("Other side", theirs);
        await AddedAsync(other, Ann);
        var closed = await TeamAsync("Other closed", theirs);
        await CloseAsync(closed);
        var before = await WrittenAsync();

        Assert.That(await NamesAsync(holder), Is.EqualTo(Of("Own side")));
        foreach (var hidden in new[] { other, closed })
        {
            var routes = AdminRoutes(hidden, Ann);
            var unknown = AdminRoutes(999999, Ann);
            foreach (var index in new[] { 2, 3, 6, 7, 8 })
            {
                var reply = await kit.SendAsync(holder, routes[index].Method, routes[index].Path, routes[index].Json);
                var reference = await kit.SendAsync(holder, unknown[index].Method, unknown[index].Path, unknown[index].Json);

                Refused(reply, HttpStatusCode.NotFound, NotFound);
                Assert.That(reply.Body, Is.EqualTo(reference.Body), routes[index].Path);
            }
        }

        Refused(await CreateAsync("T", theirs, null, holder), HttpStatusCode.Forbidden, NotThatSide);
        Refused(await PatchAsync($"{Teams}/{own}", $$"""{"gender":{{theirs}}}""", holder), HttpStatusCode.Forbidden, NotThatSide);
        Assert.That((await CreateAsync("T", mine, other, holder)).Body, Is.EqualTo((await CreateAsync("T", mine, 999999, holder)).Body), "a parent on the other side reads as unknown");
        Assert.That((await PatchAsync($"{Teams}/{own}", $$"""{"parent_id":{{other}}}""", holder)).Body, Is.EqualTo((await PatchAsync($"{Teams}/{own}", """{"parent_id":999999}""", holder)).Body));
        Assert.That(await WrittenAsync(), Is.EqualTo(before));
    }

    [Test]
    public async Task TC_R7_02_a_grant_by_the_super_admin_works_at_the_next_request_and_stops_at_its_revoke()
    {
        await TeamAsync("Gents team", 1);
        await TeamAsync("Ladies team", 2);
        Refused(await GetAsync(Teams, Plain), HttpStatusCode.Forbidden, NoRight);
        var member = await GetAsync($"/admin/permissions/members/{Plain}");
        var grantable = member.Json!["grantable"]!.AsArray().Where(p => ((string)p!["name"]!).StartsWith("teams:", StringComparison.Ordinal)).ToList();
        Assert.That(grantable.Select(p => $"{p!["name"]}|{p["reach"]}"), Is.EqualTo(Of(
            "teams:manage:all|In every class and for every member", "teams:manage:gents|Gents teams only", "teams:manage:ladies|Ladies teams only")));

        var granted = await PostAsync($"/admin/permissions/members/{Plain}/grants", """{"permission":"teams:manage:gents","reason":"Keeps the gents teams"}""");
        Assert.That(granted.Status, Is.EqualTo(HttpStatusCode.OK), granted.Body);
        Assert.That(await NamesAsync(Plain), Is.EqualTo(Of("Gents team")));

        var id = (int)granted.Json!["granted"]![0]!["id"]!;
        await PostAsync($"/admin/permissions/grants/{id}/revoke", """{"reason":"Done"}""");
        Refused(await GetAsync(Teams, Plain), HttpStatusCode.Forbidden, NoRight);
    }

    [Test]
    public async Task TC_R12_01_a_member_without_the_right_reads_the_same_permissions_as_before()
    {
        var plain = (await GetAsync("/me/permissions", Plain)).Json!;
        var holder = (await GetAsync("/me/permissions", HrGents)).Json!;

        Assert.That(plain["permissions"]!.AsArray(), Has.Count.EqualTo(21));
        Assert.That(plain.ToJsonString(), Does.Not.Contain("teams:"));
        Assert.That((bool)plain["navigation"]!["manage"]!, Is.False);
        Assert.That(holder["permissions"]!.AsArray().Select(p => (string)p!), Has.Member("teams:manage:gents"));
        Assert.That((bool)holder["navigation"]!["manage"]!, Is.True);
    }

    [Test]
    public async Task TC_R15_01_each_holder_lists_exactly_their_reach_with_members_and_positions()
    {
        var gents = await TeamAsync("Bravo gents", 1);
        await TeamAsync("Alpha gents", 1);
        var ladies = await TeamAsync("Alpha ladies", 2);
        await AddedAsync(gents, Ann, "coordinator");
        await AddedAsync(ladies, Bea, "data_administrator");

        Assert.That(await NamesAsync(Super), Is.EqualTo(Of("Alpha gents", "Bravo gents", "Alpha ladies")), "by gender, then name");
        Assert.That(await NamesAsync(HrGents), Is.EqualTo(Of("Alpha gents", "Bravo gents")));
        Assert.That(await NamesAsync(HrLadies), Is.EqualTo(Of("Alpha ladies")));
        Assert.That((await GetAsync(Teams, HrGents)).Json!["genders"]!.ToJsonString(), Is.EqualTo("[1]"));
        Assert.That((await GetAsync(Teams, HrLadies)).Json!["genders"]!.ToJsonString(), Is.EqualTo("[2]"));
        Assert.That(Members((await ListAsync(HrGents))[1]), Is.EqualTo(Of("coordinator:Tm Ann")));
        Assert.That(Members((await ListAsync(HrLadies))[0]), Is.EqualTo(Of("data_administrator:Tm Bea")));
        Refused(await GetAsync(Teams, Plain), HttpStatusCode.Forbidden, NoRight);
    }
}
