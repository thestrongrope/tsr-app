using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// GET /admin/parent-links against a real database: PHP's parent_links.php list (models/guardians.php adminLinks): who may open it, the gender scope,
/// the token filter, newest id first, the columns, and the page bound added here (PHP has none).
/// </summary>
public sealed class ParentLinksAdminTests
{
    private const int Super = 900701;
    private const int GentsAdmin = 900702;
    private const int Plain = 900703;
    private const int GentsChild = 900711;
    private const int LadiesChild = 900712;
    private const int ParentOne = 900721;

    private MembershipTestKit _kit = null!;
    private int _superId;
    private int _gentsAdminId;
    private int _gentsChildId;

    [OneTimeSetUp]
    public void Start() => _kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => _kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        _superId = await MembershipTestKit.AddMemberAsync(Super, "Super Person", "1");
        _gentsAdminId = await MembershipTestKit.AddMemberAsync(GentsAdmin, "Gents Admin", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Plain Member", "1");
        _gentsChildId = await MembershipTestKit.AddMemberAsync(GentsChild, "Gents Child", "1");
        await MembershipTestKit.AddMemberAsync(LadiesChild, "Ladies Child", "2");
        await MembershipTestKit.AddMemberAsync(ParentOne, "Parent One", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({_superId}, 1), ({_gentsAdminId}, 3)");
    }

    [Test]
    public async Task A_super_admin_sees_every_childs_links_newest_id_first_with_PHPs_columns()
    {
        await AddLinkAsync(ParentOne, GentsChild, "father", "active", createdBy: _gentsAdminId);
        await AddLinkAsync(ParentOne, LadiesChild, "mother", "revoked", createdBy: _gentsAdminId, revokedBy: _superId);

        var reply = await _kit.SendAsync(Super, HttpMethod.Get, "/admin/parent-links");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var body = reply.Json!;
        Assert.That(body["total"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(body["page"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(body["pageSize"]!.GetValue<int>(), Is.EqualTo(50));
        var items = body["items"]!.AsArray();
        Assert.That(items.Select(i => i!["child_token"]!.GetValue<int>()), Is.EqualTo([LadiesChild, GentsChild]), "newest id first");
        Assert.That(items[0]!["id"]!.GetValue<int>(), Is.GreaterThan(items[1]!["id"]!.GetValue<int>()));
        Assert.That(items[0]!["child_name"]!.GetValue<string>(), Is.EqualTo("Ladies Child"));
        Assert.That(items[0]!["child_gender"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(items[0]!["parent_token"]!.GetValue<int>(), Is.EqualTo(ParentOne));
        Assert.That(items[0]!["parent_name"]!.GetValue<string>(), Is.EqualTo("Parent One"));
        Assert.That(items[0]!["relationship"]!.GetValue<string>(), Is.EqualTo("mother"));
        Assert.That(items[0]!["status"]!.GetValue<string>(), Is.EqualTo("revoked"));
        Assert.That(items[0]!["source"]!.GetValue<string>(), Is.EqualTo("token_entry"));
        Assert.That(items[0]!["created_at"]!.GetValue<string>(), Is.EqualTo("2026-01-01 09:00:00"));
        Assert.That(items[0]!["created_by_name"]!.GetValue<string>(), Is.EqualTo("Gents Admin"));
        Assert.That(items[0]!["revoked_at"]!.GetValue<string>(), Is.EqualTo("2026-01-02 09:00:00"));
        Assert.That(items[0]!["revoked_by_name"]!.GetValue<string>(), Is.EqualTo("Super Person"));
        Assert.That(items[1]!["revoked_at"], Is.Null);
        Assert.That(items[1]!["revoked_by_name"], Is.Null);
        Assert.That(items[1]!["child_gender"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_gents_admin_sees_only_gents_children()
    {
        await AddLinkAsync(ParentOne, GentsChild, "father", "active", createdBy: _gentsAdminId);
        await AddLinkAsync(ParentOne, LadiesChild, "mother", "active", createdBy: _gentsAdminId);

        var reply = await _kit.SendAsync(GentsAdmin, HttpMethod.Get, "/admin/parent-links");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Json!["items"]!.AsArray().Select(i => i!["child_token"]!.GetValue<int>()), Is.EqualTo([GentsChild]));
        Assert.That(reply.Json!["total"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_plain_member_is_refused_and_a_signed_out_caller_is_a_401()
    {
        await AddLinkAsync(ParentOne, GentsChild, "father", "active", createdBy: _gentsAdminId);

        var plain = await _kit.SendAsync(Plain, HttpMethod.Get, "/admin/parent-links");
        var anonymous = await _kit.SendUnsignedAsync(HttpMethod.Get, "/admin/parent-links");

        Assert.That(plain.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(plain.Detail, Is.EqualTo("You do not have permission to do that"));
        Assert.That(anonymous.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task The_token_filter_matches_the_parent_or_the_child_and_a_non_number_filters_nothing()
    {
        await AddLinkAsync(ParentOne, GentsChild, "father", "active", createdBy: _gentsAdminId);
        await AddLinkAsync(900722, LadiesChild, "mother", "active", createdBy: _gentsAdminId);

        Assert.That(await TokensAsync("?token=" + ParentOne), Is.EqualTo([GentsChild]), "by parent token");
        Assert.That(await TokensAsync("?token=" + LadiesChild), Is.EqualTo([LadiesChild]), "by child token");
        Assert.That(await TokensAsync("?token=abc"), Has.Count.EqualTo(2), "not numeric: no filter");
        Assert.That(await TokensAsync("?token=0"), Has.Count.EqualTo(2), "zero or less: no filter");
        Assert.That(await TokensAsync("?token=999999"), Is.Empty);
    }

    [Test]
    public async Task An_invite_not_yet_used_has_no_parent_and_a_link_to_a_child_nobody_holds_is_left_out()
    {
        await TestDatabase.ExecuteAsync(
            "insert into membership.user_guardians (child_token, status, source, code, expires_at, created_by) values "
            + $"({GentsChild}, 'invited', 'link', 'cccccccccccccccccccccccccccccc01', '2099-01-01 00:00:00+00', {_gentsAdminId})");
        await AddLinkAsync(ParentOne, 900799, "father", "active", createdBy: _gentsAdminId);

        var reply = await _kit.SendAsync(Super, HttpMethod.Get, "/admin/parent-links");

        var items = reply.Json!["items"]!.AsArray();
        Assert.That(items, Has.Count.EqualTo(1));
        Assert.That(items[0]!["status"]!.GetValue<string>(), Is.EqualTo("invited"));
        Assert.That(items[0]!["parent_token"], Is.Null);
        Assert.That(items[0]!["parent_name"], Is.Null);
        Assert.That(items[0]!["relationship"], Is.Null);
        Assert.That(reply.Json!["total"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public async Task The_list_is_paged_and_the_page_size_is_bounded()
    {
        for (var i = 0; i < 3; i++)
        {
            await AddLinkAsync(900730 + i, GentsChild, "father", "active", createdBy: _gentsAdminId);
        }

        var second = await _kit.SendAsync(Super, HttpMethod.Get, "/admin/parent-links?page=2&pageSize=2");
        var huge = await _kit.SendAsync(Super, HttpMethod.Get, "/admin/parent-links?page=0&pageSize=100000");

        Assert.That(second.Json!["total"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(second.Json!["page"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(second.Json!["items"]!.AsArray(), Has.Count.EqualTo(1));
        Assert.That(huge.Json!["page"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(huge.Json!["pageSize"]!.GetValue<int>(), Is.EqualTo(100));
    }

    [Test]
    public async Task A_super_admin_revokes_an_active_link_and_the_row_records_who_and_when()
    {
        var id = await AddLinkReturningIdAsync(ParentOne, GentsChild, "active");
        var outboxBefore = await MembershipTestKit.CountAsync("platform.outbox");

        var reply = await _kit.SendAsync(Super, HttpMethod.Delete, "/admin/parent-links/" + id);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NoContent), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("membership.user_guardians", $"id = {id} and status = 'revoked' and revoked_by = {_superId} and revoked_at > now() - interval '1 minute'"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.EqualTo(outboxBefore), "PHP's adminRevoke writes the row only");
    }

    [Test]
    public async Task A_gents_admin_revokes_a_gents_child_but_not_a_ladies_child()
    {
        var gents = await AddLinkReturningIdAsync(ParentOne, GentsChild, "active");
        var ladies = await AddLinkReturningIdAsync(ParentOne, LadiesChild, "active");

        var refused = await _kit.SendAsync(GentsAdmin, HttpMethod.Delete, "/admin/parent-links/" + ladies);
        var allowed = await _kit.SendAsync(GentsAdmin, HttpMethod.Delete, "/admin/parent-links/" + gents);

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(refused.Detail, Is.EqualTo("You do not have permission to do that"));
        Assert.That(await MembershipTestKit.CountAsync("membership.user_guardians", $"id = {ladies} and status = 'active'"), Is.EqualTo(1));
        Assert.That(allowed.Status, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task A_gents_admin_cannot_revoke_a_link_whose_child_token_a_ladies_member_also_holds()
    {
        var twin = await TestDatabase.ScalarAsync<int>(
            $"insert into identity.users (token, email) values ({GentsChild}, 'twin@example.invalid') returning id", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync($"insert into membership.member_profiles (user_id, name, gender) values ({twin}, 'Ladies Holder Of The Same Token', '2')");
        var shared = await AddLinkReturningIdAsync(ParentOne, GentsChild, "active");

        var refused = await _kit.SendAsync(GentsAdmin, HttpMethod.Delete, "/admin/parent-links/" + shared);
        var stillActive = await MembershipTestKit.CountAsync("membership.user_guardians", $"id = {shared} and status = 'active'");
        var allowed = await _kit.SendAsync(Super, HttpMethod.Delete, "/admin/parent-links/" + shared);

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(stillActive, Is.EqualTo(1));
        Assert.That(allowed.Status, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task Every_holder_of_the_child_token_is_read_however_many_there_are()
    {
        await TestDatabase.ScalarAsync<int>(
            $"with added as (insert into identity.users (token, email) select {GentsChild}, 'gents.twin' || n || '@example.invalid' from generate_series(1, 25) n returning 1) select count(*)::int from added",
            TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync(
            $"insert into membership.member_profiles (user_id, name, gender) select id, 'Gents Twin', '1' from identity.users where email like 'gents.twin%'");
        var last = await TestDatabase.ScalarAsync<int>(
            $"insert into identity.users (token, email) values ({GentsChild}, 'last.twin@example.invalid') returning id", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync($"insert into membership.member_profiles (user_id, name, gender) values ({last}, 'Ladies Holder Added Last', '2')");
        var shared = await AddLinkReturningIdAsync(ParentOne, GentsChild, "active");

        var refused = await _kit.SendAsync(GentsAdmin, HttpMethod.Delete, "/admin/parent-links/" + shared);

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await MembershipTestKit.CountAsync("membership.user_guardians", $"id = {shared} and status = 'active'"), Is.EqualTo(1));
    }

    [Test]
    public async Task An_invited_or_already_revoked_link_and_an_unknown_id_are_a_404_and_stay_unchanged()
    {
        var revoked = await AddLinkReturningIdAsync(ParentOne, GentsChild, "revoked");
        await TestDatabase.ExecuteAsync(
            "insert into membership.user_guardians (child_token, status, source, code, expires_at, created_by) values "
            + $"({GentsChild}, 'invited', 'link', 'dddddddddddddddddddddddddddddd01', '2099-01-01 00:00:00+00', {_gentsAdminId})");
        var invited = await TestDatabase.ScalarAsync<int>("select id from membership.user_guardians where status = 'invited'", TestDatabase.OwnerConnection);

        foreach (var id in new[] { revoked, invited })
        {
            var reply = await _kit.SendAsync(Super, HttpMethod.Delete, "/admin/parent-links/" + id);
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NotFound), reply.Body);
            Assert.That(reply.Detail, Is.EqualTo("Active link not found"));
        }

        Assert.That((await _kit.SendAsync(Super, HttpMethod.Delete, "/admin/parent-links/999999")).Detail, Is.EqualTo("Link not found"));
        Assert.That((await _kit.SendAsync(Super, HttpMethod.Delete, "/admin/parent-links/abc")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await MembershipTestKit.CountAsync("membership.user_guardians", $"id = {revoked} and revoked_by is null"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("membership.user_guardians", $"id = {invited} and status = 'invited' and revoked_at is null"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_link_to_a_child_nobody_holds_is_not_found_and_a_plain_member_is_refused_first()
    {
        var orphan = await AddLinkReturningIdAsync(ParentOne, 900799, "active");
        var real = await AddLinkReturningIdAsync(ParentOne, GentsChild, "active");

        var none = await _kit.SendAsync(Super, HttpMethod.Delete, "/admin/parent-links/" + orphan);
        var plain = await _kit.SendAsync(Plain, HttpMethod.Delete, "/admin/parent-links/" + real);
        var plainUnknown = await _kit.SendAsync(Plain, HttpMethod.Delete, "/admin/parent-links/999999");
        var anonymous = await _kit.SendUnsignedAsync(HttpMethod.Delete, "/admin/parent-links/" + real);

        Assert.That(none.Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(plain.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(plainUnknown.Status, Is.EqualTo(HttpStatusCode.Forbidden), "a plain member learns nothing about ids");
        Assert.That(anonymous.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(await MembershipTestKit.CountAsync("membership.user_guardians", "status = 'active'"), Is.EqualTo(2));
    }

    private static Task<int> AddLinkReturningIdAsync(int parentToken, int childToken, string status) =>
        TestDatabase.ScalarAsync<int>(
            "insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by, created_at, activated_at, revoked_at) values "
            + $"({parentToken}, {childToken}, 'father', '{status}', 'token_entry', 0, '2026-01-01 09:00:00+00', '2026-01-01 09:00:00+00', {(status == "revoked" ? "'2026-01-02 09:00:00+00'" : "null")}) returning id",
            TestDatabase.OwnerConnection);

    private async Task<List<int>> TokensAsync(string query)
    {
        var reply = await _kit.SendAsync(Super, HttpMethod.Get, "/admin/parent-links" + query);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!["items"]!.AsArray().Select(i => i!["child_token"]!.GetValue<int>()).ToList();
    }

    private static Task AddLinkAsync(int parentToken, int childToken, string relationship, string status, int createdBy, int? revokedBy = null) =>
        TestDatabase.ExecuteAsync(
            "insert into membership.user_guardians (parent_token, child_token, relationship, status, source, created_by, created_at, activated_at, revoked_by, revoked_at) values "
            + $"({parentToken}, {childToken}, '{relationship}', '{status}', 'token_entry', {createdBy}, '2026-01-01 09:00:00+00', '2026-01-01 09:00:00+00', "
            + $"{(revokedBy is null ? "null" : revokedBy.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))}, {(status == "revoked" ? "'2026-01-02 09:00:00+00'" : "null")})");
}
