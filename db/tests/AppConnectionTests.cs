using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;
using Tsr.Identity.Api;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// Issue 535, the sign-in for connected AI apps (identity), over HTTP against the real database as the limited role. The test cases are those the plan (PR 536) gives to DB-C.
/// /mcp is mapped by reporting; here <c>/connector-test</c>, an endpoint of this test marked <c>RequireConnection()</c>, stands for it.
/// Members: tokens 926001 (super admin), 926002 (gents admin), 926003 (no role), <c>m&lt;token&gt;@example.invalid</c>.
/// </summary>
public sealed class AppConnectionTests
{
    private const int Super = 926001;
    private const int Admin = 926002;
    private const int Plain = 926003;

    private static readonly HttpStatusCode[] OneAllowed = [HttpStatusCode.OK, HttpStatusCode.NotFound];
    private static readonly HttpStatusCode[] OneExchanged = [HttpStatusCode.OK, HttpStatusCode.BadRequest];

    private int superId;
    private int adminId;
    private int plainId;

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate identity.account_deletion_requests, identity.app_connections, identity.app_connection_keys, platform.report_runs restart identity cascade");
        superId = await MembershipTestKit.AddMemberAsync(Super, "Super Person");
        adminId = await MembershipTestKit.AddMemberAsync(Admin, "Admin Person");
        plainId = await MembershipTestKit.AddMemberAsync(Plain, "Plain Person");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({superId}, 1), ({adminId}, 3)");
    }

    [Test]
    public async Task TC_REP_R82_01_A_sign_in_gives_the_AI_app_our_code_and_keys_and_no_member_token()
    {
        using var api = new Connector();
        var flow = new Flow();

        var request = await api.AuthorizeAsync(flow);
        var back = await api.AllowAsync(Super, request);
        var keys = await api.ExchangeAsync(flow, back.Code);

        Assert.Multiple(() =>
        {
            Assert.That(back.Address, Is.EqualTo(flow.Redirect));
            Assert.That(back.State, Is.EqualTo(flow.State));
            Assert.That(back.Issuer, Is.EqualTo(Connector.Url));
            Assert.That(back.Code, Does.Match("^[A-Za-z0-9_-]{43}$"));
            Assert.That(string.Join(" ", keys.Json.Select(p => p.Key)), Is.EqualTo("access_token token_type expires_in refresh_token scope"));
            Assert.That(keys.Access, Does.Match("^[A-Za-z0-9_-]{43}$"));
            Assert.That((string?)keys.Json["token_type"], Is.EqualTo("Bearer"));
            Assert.That((int?)keys.Json["expires_in"], Is.EqualTo(3600));
            Assert.That((string?)keys.Json["scope"], Is.EqualTo("reports"));
            Assert.That(keys.NoStore, Is.True);
        });
        Assert.That(await api.ConnectorAsync(keys.Access), Is.EqualTo((HttpStatusCode.OK, $"{Super} claude-code")));

        // Only hashes are stored: no column of either table holds a key as it was sent.
        var stored = await TextOfAsync("select row_to_json(t)::text from identity.app_connection_keys t union all select row_to_json(t)::text from identity.app_connections t");
        Assert.That(stored, Does.Not.Contain(keys.Access).And.Not.Contain(keys.Renewal).And.Not.Contain(back.Code).And.Not.Contain(request));
        Assert.That(await CountAsync("identity.app_connection_keys", $"kind = 'access' and key_hash = '{Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(keys.Access)))}'"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R83_01_The_page_names_the_app_and_without_Allow_no_code_exists()
    {
        using var api = new Connector();

        var request = await api.AuthorizeAsync(new Flow());
        var named = await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + request);
        var mayNot = await api.MemberAsync(Plain, HttpMethod.Get, "/connected-apps/requests/" + request);
        var mayNotAllow = await api.MemberAsync(Plain, HttpMethod.Post, $"/connected-apps/requests/{request}/allow");

        Assert.Multiple(() =>
        {
            Assert.That((named.Status, (string?)named.Json["app"]), Is.EqualTo((HttpStatusCode.OK, "Claude Code")));
            Assert.That(mayNot.Status, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(mayNotAllow.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        });
        Assert.That(await CountAsync("identity.app_connection_keys", "kind <> 'request'"), Is.Zero);
        Assert.That(await CountAsync("identity.app_connections"), Is.Zero);

        var refused = await api.MemberAsync(Super, HttpMethod.Post, $"/connected-apps/requests/{request}/refuse");
        var back = new Back((string)refused.Json["redirect"]!);

        Assert.That((back.Error, back.State, back.Issuer), Is.EqualTo(("access_denied", "state-1", Connector.Url)));
        Assert.That(await CountAsync("identity.app_connection_keys", "kind = 'code'"), Is.Zero);
        // A request is used once.
        Assert.That((await api.MemberAsync(Super, HttpMethod.Post, $"/connected-apps/requests/{request}/allow")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + request)).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task TC_REP_R83_01_A_request_is_over_after_10_minutes_and_is_allowed_only_once()
    {
        using var api = new Connector();
        var old = await api.AuthorizeAsync(new Flow());
        await TestDatabase.ExecuteAsync("update identity.app_connection_keys set expires_at = expires_at - interval '10 minutes'");

        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + old)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Post, $"/connected-apps/requests/{old}/allow")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/nonsense")).Status, Is.EqualTo(HttpStatusCode.NotFound));

        var request = await api.AuthorizeAsync(new Flow());
        var both = await Task.WhenAll(
            api.MemberAsync(Super, HttpMethod.Post, $"/connected-apps/requests/{request}/allow"),
            api.MemberAsync(Admin, HttpMethod.Post, $"/connected-apps/requests/{request}/allow"));

        Assert.That(both.Select(r => r.Status).Order(), Is.EqualTo(OneAllowed));
        Assert.That(await CountAsync("identity.app_connections"), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R83_01_During_a_pilot_only_the_listed_members_may_connect()
    {
        using var api = new Connector(users: superId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var request = await api.AuthorizeAsync(new Flow());

        Assert.That((await api.MemberAsync(Admin, HttpMethod.Get, "/connected-apps/requests/" + request)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await api.MemberAsync(Admin, HttpMethod.Post, $"/connected-apps/requests/{request}/allow")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await CountAsync("identity.app_connections"), Is.Zero);
        Assert.That((bool?)(await api.MemberAsync(Admin, HttpMethod.Get, "/connected-apps")).Json["canConnect"], Is.False);
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + request)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_REP_R148_01_An_unknown_app_or_another_return_address_is_refused_and_nothing_is_redirected()
    {
        using var api = new Connector();
        var flow = new Flow();
        var stranger = "https://stranger.invalid/client\r\n\u001b[31m" + new string('x', 300);

        var replies = new[]
        {
            await api.GetAsync(flow.AuthorizePath(clientId: stranger)),
            await api.GetAsync(flow.AuthorizePath(clientId: Flow.ChatGpt, redirect: flow.Redirect)),
            await api.GetAsync(flow.AuthorizePath(redirect: "https://other.invalid/callback\r\n")),
            await api.GetAsync(flow.AuthorizePath() + "&redirect_uri=https%3A%2F%2Fstranger.invalid%2Fcallback"),
            await api.GetAsync("/oauth/authorize"),
        };

        Assert.Multiple(() =>
        {
            Assert.That(replies.Select(r => r.Status), Has.All.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(replies.Select(r => r.Location), Has.All.Null);
        });
        Assert.That(await CountAsync("identity.app_connection_keys"), Is.Zero);
        var logged = api.Logs.Single(l => l.Contains("stranger.invalid/client", StringComparison.Ordinal));
        Assert.That(logged.Any(char.IsControl), Is.False);
        // The address is recorded too, so that a genuine app that moved can be added.
        Assert.That(api.Logs.Single(l => l.Contains("other.invalid", StringComparison.Ordinal)), Does.Contain("https://other.invalid/callback").And.Not.Contain("\n"));
        Assert.That(logged, Does.Contain("https://stranger.invalid/client[31m").And.Not.Contain(new string('x', 200)));
    }

    [TestCase("response_type", "token", "unsupported_response_type")]
    [TestCase("code_challenge_method", "plain", "invalid_request")]
    [TestCase("code_challenge", "short", "invalid_request")]
    [TestCase("resource", "https://other.invalid/mcp", "invalid_target")]
    [TestCase("state", "a\0b", "invalid_request")]
    public async Task TC_REP_R84_01_A_listed_app_with_its_own_address_is_told_what_is_wrong(string parameter, string value, string error)
    {
        using var api = new Connector();
        var flow = new Flow();

        var reply = await api.GetAsync(flow.AuthorizePath(replace: (parameter, value)));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Redirect));
        var back = new Back(reply.Location!);
        Assert.That((back.Address, back.Error, back.State, back.Issuer), Is.EqualTo((flow.Redirect, error, parameter == "state" ? null : flow.State, Connector.Url)));
        Assert.That(await CountAsync("identity.app_connection_keys"), Is.Zero);
    }

    // Gemini's state is longer than 1,000 characters; Google refuses a return without it (31 Dec 2026).
    [Test]
    public async Task TC_REP_R84_02_A_long_state_comes_back_whole()
    {
        using var api = new Connector();
        var flow = new Flow { ClientId = "gemini", Redirect = Flow.Gemini, State = string.Concat(Enumerable.Repeat("aB3-_.=/", 750)) };

        var back = await api.AllowAsync(Super, await api.AuthorizeAsync(flow));

        Assert.That(back.State, Is.EqualTo(flow.State));
        Assert.That((await api.ExchangeAsync(flow, back.Code)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_REP_R84_03_A_sign_in_sent_back_is_logged_with_its_reason_and_never_its_state()
    {
        using var api = new Connector();
        var tooLong = new string('s', 8001);

        await api.GetAsync(new Flow { ClientId = "gemini", Redirect = Flow.Gemini }.AuthorizePath(replace: ("state", tooLong)));

        Assert.That(
            api.Logs.Single(l => l.StartsWith("connector.sign_in_refused", StringComparison.Ordinal)),
            Is.EqualTo("connector.sign_in_refused error=invalid_request app=gemini state_length=8001"));
    }

    [Test]
    public async Task TC_REP_R85_01_A_member_sees_and_ends_only_their_own_and_a_super_admin_can_end_any()
    {
        using var api = new Connector();
        var mine = await api.ConnectAsync(Super);
        var theirs = await api.ConnectAsync(Admin);

        var list = await api.MemberAsync(Admin, HttpMethod.Get, "/connected-apps");
        var listed = list.Json["apps"]!.AsArray();
        var superOwn = (await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps")).Json["apps"]!.AsArray();

        Assert.Multiple(() =>
        {
            Assert.That((bool?)list.Json["canConnect"], Is.True);
            Assert.That((string?)list.Json["address"], Is.EqualTo(Connector.Url + "/mcp"));
            Assert.That(listed, Has.Count.EqualTo(1));
            Assert.That((string?)listed[0]!["app"], Is.EqualTo("Claude Code"));
            Assert.That((string?)listed[0]!["connectedAt"], Does.Match(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$"));
            Assert.That(listed[0]!["lastUsedAt"], Is.Null);
            Assert.That(superOwn, Has.Count.EqualTo(1));
        });

        var superConnection = (int)superOwn[0]!["id"]!;
        Assert.That((await api.MemberAsync(Admin, HttpMethod.Delete, "/connected-apps/" + superConnection)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await api.ConnectorAsync(mine.Access)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await api.MemberAsync(Admin, HttpMethod.Get, "/admin/connected-apps")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await api.MemberAsync(Admin, HttpMethod.Delete, "/admin/connected-apps/" + superConnection)).Status, Is.EqualTo(HttpStatusCode.Forbidden));

        var all = (await api.MemberAsync(Super, HttpMethod.Get, "/admin/connected-apps")).Json["apps"]!.AsArray();
        Assert.That(string.Join(", ", all.Select(a => (string)a!["person"]!).Order()), Is.EqualTo("Admin Person, Super Person"));
        var adminConnection = (int)all.Single(a => (string)a!["person"]! == "Admin Person")!["id"]!;

        Assert.That((await api.MemberAsync(Super, HttpMethod.Delete, "/admin/connected-apps/" + adminConnection)).Status, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Delete, "/admin/connected-apps/" + adminConnection)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await api.ConnectorAsync(theirs.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.RenewAsync(theirs.Renewal)).Error, Is.EqualTo("invalid_grant"));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Delete, "/connected-apps/" + superConnection)).Status, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That((await api.ConnectorAsync(mine.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps")).Json["apps"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R87_01_A_connector_key_opens_no_member_route_and_a_member_token_does_not_open_the_connector()
    {
        using var api = new Connector();
        var keys = await api.ConnectAsync(Super);
        // The real verifier: the stub of the other tests would take any request for a signed-in member.
        using var real = new Connector(realSignIn: true);
        var routes = CatalogRoutes().Where(r => r.Auth is not ("public" or "connection")).ToList();
        Assert.That(routes, Has.Count.GreaterThan(200));

        var opened = new List<string>();
        foreach (var route in routes)
        {
            var reply = await real.BearerAsync(new HttpMethod(route.Method), route.Path + "?format=xlsx", keys.Access);
            if (reply.Status != HttpStatusCode.Unauthorized)
            {
                opened.Add($"{route.Method} {route.Path} {(int)reply.Status}");
            }
        }

        Assert.That(opened, Is.Empty);
        Assert.That((await real.BearerAsync(HttpMethod.Get, "/quiz/info?code=x1", keys.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));

        // And the other way: a sign-in token as a member holds it is not a connector key.
        var member = await real.BearerAsync(HttpMethod.Post, "/connector-test", "eyJhbGciOiJub25lIn0.eyJzdWIiOiJ1aWQtOTI2MDAxIn0.");
        Assert.That(member.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(member.Challenge, Is.EqualTo($"Bearer resource_metadata=\"{Connector.Url}/.well-known/oauth-protected-resource/mcp\", scope=\"reports\""));
        // A renewal key and a code are not access keys.
        Assert.That((await real.ConnectorAsync(keys.Renewal)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await real.ConnectorAsync(keys.Access)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_REP_R87_02_A_connection_unused_for_90_days_is_over()
    {
        using var api = new Connector();
        var keys = await api.ConnectAsync(Super);
        await TestDatabase.ExecuteAsync("update identity.app_connections set created_at = now() - interval '200 days', last_used_at = now() - interval '89 days'");
        var renewed = await api.RenewAsync(keys.Renewal);
        Assert.That(renewed.Status, Is.EqualTo(HttpStatusCode.OK));

        await TestDatabase.ExecuteAsync("update identity.app_connections set last_used_at = now() - interval '91 days'");

        Assert.That((await api.RenewAsync(renewed.Renewal)).Error, Is.EqualTo("invalid_grant"));
        Assert.That((await api.ConnectorAsync(renewed.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps")).Json["apps"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R97_01_With_nobody_named_every_connector_route_is_404()
    {
        string access;
        using (var on = new Connector())
        {
            access = (await on.ConnectAsync(Super)).Access;
        }

        using var off = new Connector(users: "");
        var flow = new Flow();
        var replies = new Dictionary<string, HttpStatusCode>
        {
            ["protected resource"] = (await off.GetAsync("/.well-known/oauth-protected-resource/mcp")).Status,
            ["authorization server"] = (await off.GetAsync("/.well-known/oauth-authorization-server")).Status,
            ["authorize"] = (await off.GetAsync(flow.AuthorizePath())).Status,
            ["register"] = (await off.RegisterAsync(Flow.Gemini)).Status,
            ["token"] = (await off.ExchangeAsync(flow, "code")).Status,
            ["request"] = (await off.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/x")).Status,
            ["allow"] = (await off.MemberAsync(Super, HttpMethod.Post, "/connected-apps/requests/x/allow")).Status,
            ["refuse"] = (await off.MemberAsync(Super, HttpMethod.Post, "/connected-apps/requests/x/refuse")).Status,
            ["list"] = (await off.MemberAsync(Super, HttpMethod.Get, "/connected-apps")).Status,
            ["delete"] = (await off.MemberAsync(Super, HttpMethod.Delete, "/connected-apps/1")).Status,
            ["admin list"] = (await off.MemberAsync(Super, HttpMethod.Get, "/admin/connected-apps")).Status,
            ["admin delete"] = (await off.MemberAsync(Super, HttpMethod.Delete, "/admin/connected-apps/1")).Status,
            ["connector"] = (await off.ConnectorAsync(access)).Status,
            ["connector without a key"] = (await off.BearerAsync(HttpMethod.Post, "/connector-test", null)).Status,
        };

        Assert.That(replies.Where(r => r.Value != HttpStatusCode.NotFound), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R98_01_Completing_an_account_deletion_deletes_the_connections_and_the_log()
    {
        using var api = new Connector();
        var gone = await api.ConnectAsync(Admin);
        var kept = await api.ConnectAsync(Super);
        await TestDatabase.ExecuteAsync($"insert into platform.report_runs (user_id, report_key, version, kind, gender, searched, rows) values ({adminId}, 'class-summary', 1, 'view', 1, false, 3), ({superId}, 'class-summary', 1, 'view', 1, false, 3)");
        await TestDatabase.ExecuteAsync(
            $"insert into identity.account_deletion_requests (id, token, status, source, requested_at, confirmation_sent_at) values (9926001, {Admin}, 'pending', 'app', now(), now())");

        var reply = await api.MemberAsync(Super, HttpMethod.Post, "/admin/deletion-requests/9926001/complete");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await CountAsync("identity.app_connections", $"user_id = {adminId}"), Is.Zero);
        Assert.That(await CountAsync("identity.app_connection_keys", "connection_id is not null"), Is.EqualTo(3), "the other member's code and two keys");
        Assert.That(await CountAsync("platform.report_runs", $"user_id = {adminId}"), Is.Zero);
        Assert.That((await api.ConnectorAsync(gone.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.ConnectorAsync(kept.Access)).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task TC_REP_R98_01_Removing_a_users_row_removes_its_connections()
    {
        using var api = new Connector();
        await api.ConnectAsync(Admin);

        await TestDatabase.ExecuteAsync($"delete from access.user_roles where user_id = {adminId}; delete from membership.member_profiles where user_id = {adminId}; delete from identity.users where id = {adminId}");

        Assert.That(await CountAsync("identity.app_connections"), Is.Zero);
        Assert.That(await CountAsync("identity.app_connection_keys", "connection_id is not null"), Is.Zero);
    }

    [TestCase("wrong verifier")]
    [TestCase("another app")]
    [TestCase("another return address")]
    [TestCase("late")]
    [TestCase("not a code")]
    [TestCase("a NUL byte")]
    public async Task TC_OAUTH_01_A_code_is_refused(string fault)
    {
        using var api = new Connector();
        var flow = new Flow();
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;
        if (fault == "late")
        {
            await TestDatabase.ExecuteAsync("update identity.app_connection_keys set expires_at = expires_at - interval '60 seconds' where kind = 'code'");
        }

        var reply = fault switch
        {
            "wrong verifier" => await api.ExchangeAsync(flow, code, verifier: new string('w', 43)),
            "another app" => await api.ExchangeAsync(flow, code, clientId: Flow.ChatGpt),
            "another return address" => await api.ExchangeAsync(flow, code, redirect: "http://localhost:1/callback"),
            "not a code" => await api.ExchangeAsync(flow, "nonsense"),
            "a NUL byte" => await api.ExchangeAsync(flow, code, redirect: "http://localhost:1/callback\0"),
            _ => await api.ExchangeAsync(flow, code),
        };

        Assert.That((reply.Status, reply.Error, reply.NoStore), Is.EqualTo((HttpStatusCode.BadRequest, "invalid_grant", true)));
    }

    [Test]
    public async Task TC_OAUTH_01_A_code_used_twice_ends_the_connection()
    {
        using var api = new Connector();
        var flow = new Flow();
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;
        var first = await api.ExchangeAsync(flow, code);

        var second = await api.ExchangeAsync(flow, code);

        Assert.That(second.Error, Is.EqualTo("invalid_grant"));
        Assert.That((await api.ConnectorAsync(first.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.RenewAsync(first.Renewal)).Error, Is.EqualTo("invalid_grant"));
    }

    [Test]
    public async Task TC_OAUTH_01_Of_two_exchanges_of_one_code_at_once_one_wins()
    {
        using var api = new Connector();
        var flow = new Flow();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;

            var both = await Task.WhenAll(api.ExchangeAsync(flow, code), api.ExchangeAsync(flow, code));

            Assert.That(both.Select(r => r.Status).Order(), Is.EqualTo(OneExchanged));
        }
    }

    [Test]
    public async Task TC_OAUTH_01_A_renewal_key_changes_and_an_old_one_ends_the_connection_after_60_seconds()
    {
        using var api = new Connector();
        var first = await api.ConnectAsync(Super);

        var second = await api.RenewAsync(first.Renewal);
        var again = await api.RenewAsync(first.Renewal);

        Assert.Multiple(() =>
        {
            Assert.That(second.Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(second.Renewal, Is.Not.EqualTo(first.Renewal));
            Assert.That(again.Status, Is.EqualTo(HttpStatusCode.OK), "two windows of one app send the same key");
        });
        Assert.That((await api.ConnectorAsync(second.Access)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await api.ConnectorAsync(again.Access)).Status, Is.EqualTo(HttpStatusCode.OK));

        await TestDatabase.ExecuteAsync("update identity.app_connection_keys set used_at = used_at - interval '61 seconds' where used_at is not null");

        Assert.That((await api.RenewAsync(first.Renewal)).Error, Is.EqualTo("invalid_grant"));
        Assert.That((await api.ConnectorAsync(second.Access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.RenewAsync(second.Renewal)).Error, Is.EqualTo("invalid_grant"));
    }

    [Test]
    public async Task The_token_route_answers_the_standard_s_errors_and_takes_only_our_own_resource()
    {
        using var api = new Connector();
        var flow = new Flow();
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;

        var replies = new[]
        {
            (await api.TokenAsync(("grant_type", "password"), ("client_id", Flow.ClaudeCode)), "unsupported_grant_type"),
            (await api.TokenAsync(("client_id", Flow.ClaudeCode)), "invalid_request"),
            (await api.TokenAsync(("grant_type", "refresh_token"), ("client_id", "https://stranger.invalid/x")), "invalid_client"),
            (await api.TokenAsync(("grant_type", "refresh_token"), ("client_id", Flow.ClaudeCode), ("client_id", Flow.ClaudeCode)), "invalid_request"),
            (await api.ExchangeAsync(flow, code, resource: "https://other.invalid/mcp"), "invalid_target"),
            (await api.TokenAsync(("grant_type", "refresh_token"), ("client_id", Flow.ClaudeCode), ("refresh_token", new string('a', 20000))), "invalid_request"),
        };

        Assert.Multiple(() =>
        {
            foreach (var (reply, error) in replies)
            {
                Assert.That((reply.Error, reply.NoStore), Is.EqualTo((error, true)));
            }
        });
        Assert.That((await api.ExchangeAsync(flow, code, resource: Connector.Url + "/mcp")).Status, Is.EqualTo(HttpStatusCode.OK));
    }

    // An app that registers with a secret in mind may name itself only in a Basic header (RFC 6749 2.3.1). We gave it no secret, so what it sends as one is not read.
    [TestCase("gemini:")]
    [TestCase("gemini:a-secret-we-never-gave")]
    public async Task TC_REP_R145_02_An_app_that_names_itself_only_in_a_Basic_header_gets_and_renews_its_keys(string credentials)
    {
        using var api = new Connector();
        var flow = new Flow { ClientId = "gemini", Redirect = Flow.Gemini };
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;

        var keys = await api.BasicTokenAsync(credentials, ("grant_type", "authorization_code"), ("code", code), ("code_verifier", flow.Verifier), ("redirect_uri", flow.Redirect));
        Assert.That(keys.Status, Is.EqualTo(HttpStatusCode.OK), keys.Body);
        var renewed = await api.BasicTokenAsync(credentials, ("grant_type", "refresh_token"), ("refresh_token", keys.Renewal));

        Assert.That(renewed.Status, Is.EqualTo(HttpStatusCode.OK), renewed.Body);
        Assert.That(await api.ConnectorAsync(renewed.Access), Is.EqualTo((HttpStatusCode.OK, $"{Super} gemini")));
    }

    [Test]
    public async Task A_Basic_header_proves_nothing_the_form_does_not()
    {
        using var api = new Connector();
        var flow = new Flow { ClientId = "gemini", Redirect = Flow.Gemini };
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;
        (string, string)[] form = [("grant_type", "authorization_code"), ("code", code), ("code_verifier", flow.Verifier), ("redirect_uri", flow.Redirect)];

        Assert.Multiple(async () =>
        {
            Assert.That((await api.BasicTokenAsync("local-app:", form)).Error, Is.EqualTo("invalid_grant"), "the code is another app's");
            Assert.That((await api.BasicTokenAsync("gemini:", [.. form, ("client_id", "local-app")])).Error, Is.EqualTo("invalid_grant"), "the form is read first");
            Assert.That((await api.BasicTokenAsync("gemini", form)).Error, Is.EqualTo("invalid_client"), "no colon, so no name");
            Assert.That((await api.HeaderTokenAsync("Basic", "not base64!", form)).Error, Is.EqualTo("invalid_client"));
            Assert.That((await api.HeaderTokenAsync("Bearer", Convert.ToBase64String("gemini:"u8), form)).Error, Is.EqualTo("invalid_client"));
        });
    }

    [Test]
    public async Task TC_REP_R148_03_A_refusal_of_keys_is_logged_with_its_reason_and_never_a_key()
    {
        using var api = new Connector();
        var flow = new Flow { ClientId = "gemini", Redirect = Flow.Gemini };
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code;
        var wrong = new string('w', 43);

        await api.ExchangeAsync(flow, code, verifier: wrong);
        await api.BasicTokenAsync("stranger\n:the-secret", ("grant_type", "refresh_token"), ("refresh_token", wrong));
        await api.TokenAsync(("grant_type", "password app=chatgpt"), ("client_id", "gemini"));
        await api.TokenAsync(("grant_type", "refresh_token"), ("client_id", "gemini"), ("refresh_token", new string('a', 20000)));

        Assert.That(
            api.Logs.Where(l => l.StartsWith("connector.token_refused", StringComparison.Ordinal)),
            Is.EqualTo((string[])
            [
                "connector.token_refused error=invalid_grant grant=authorization_code app=gemini",
                "connector.token_refused error=invalid_client grant=refresh_token app=stranger",
                "connector.token_refused error=unsupported_grant_type grant=other app=gemini",
                "connector.token_refused error=invalid_request grant=other app=",
            ]));
        Assert.That(string.Join(' ', api.Logs), Does.Not.Contain(code).And.Not.Contain(wrong).And.Not.Contain("the-secret"));
    }

    [Test]
    public async Task The_public_routes_are_limited_by_address()
    {
        using var api = new Connector();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 70; i++)
        {
            statuses.Add((await api.TokenAsync(("grant_type", "password"))).Status);
        }

        Assert.That(statuses, Has.Some.EqualTo(HttpStatusCode.TooManyRequests));
        Assert.That(statuses[0], Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task The_two_documents_name_our_addresses()
    {
        using var api = new Connector();

        var resource = JsonNode.Parse((await api.GetAsync("/.well-known/oauth-protected-resource/mcp")).Body)!;
        var server = JsonNode.Parse((await api.GetAsync("/.well-known/oauth-authorization-server")).Body)!;

        Assert.Multiple(() =>
        {
            Assert.That((string?)resource["resource"], Is.EqualTo(Connector.Url + "/mcp"));
            Assert.That((string?)resource["authorization_servers"]![0], Is.EqualTo(Connector.Url));
            Assert.That((string?)server["issuer"], Is.EqualTo(Connector.Url));
            Assert.That((string?)server["authorization_endpoint"], Is.EqualTo(Connector.Url + "/oauth/authorize"));
            Assert.That((string?)server["token_endpoint"], Is.EqualTo(Connector.Url + "/oauth/token"));
            Assert.That((string?)server["registration_endpoint"], Is.EqualTo(Connector.Url + "/oauth/register"));
            Assert.That((string?)server["code_challenge_methods_supported"]![0], Is.EqualTo("S256"));
            Assert.That((string?)server["token_endpoint_auth_methods_supported"]![0], Is.EqualTo("none"));
            Assert.That((bool?)server["client_id_metadata_document_supported"], Is.True);
            Assert.That((bool?)server["authorization_response_iss_parameter_supported"], Is.True);
        });
    }

    [TestCase("role lost", HttpStatusCode.Forbidden)]
    [TestCase("deletion pending", HttpStatusCode.Forbidden)]
    [TestCase("key over", HttpStatusCode.Unauthorized)]
    public async Task Every_request_on_the_connector_reads_the_state(string change, HttpStatusCode expected)
    {
        using var api = new Connector();
        var keys = await api.ConnectAsync(Admin);
        Assert.That((await api.ConnectorAsync(keys.Access)).Status, Is.EqualTo(HttpStatusCode.OK));

        await TestDatabase.ExecuteAsync(change switch
        {
            "role lost" => $"delete from access.user_roles where user_id = {adminId}",
            "deletion pending" => $"insert into identity.account_deletion_requests (token, status, source, requested_at) values ({Admin}, 'pending', 'app', now())",
            _ => "update identity.app_connection_keys set expires_at = now() - interval '1 second' where kind = 'access'",
        });

        Assert.That((await api.ConnectorAsync(keys.Access)).Status, Is.EqualTo(expected));
    }

    [Test]
    public async Task An_app_taken_off_the_list_is_refused_at_once()
    {
        using var api = new Connector();
        var access = (await api.ConnectAsync(Super)).Access;
        var request = await api.AuthorizeAsync(new Flow());

        await TestDatabase.ExecuteAsync("update identity.app_connections set app = 'gone'; update identity.app_connection_keys set app = 'gone' where kind = 'request'");

        Assert.That((await api.ConnectorAsync(access)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + request)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Post, $"/connected-apps/requests/{request}/allow")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase(Flow.Gemini, "gemini", "Gemini")]
    [TestCase("https://grok.com/connectors-oauth-exchange-code/", "grok", "Grok")]
    [TestCase("https://agent.meta.ai/api/hatch/oauth/callback", "meta-ai", "Meta AI")]
    [TestCase("https://chatgpt.com/connector_platform_oauth_redirect", "chatgpt", "ChatGPT")]
    [TestCase("https://claude.ai/api/mcp/auth_callback", "claude", "Claude")]
    [TestCase("http://localhost:1455/auth/callback", "local-app", "An app on your computer")]
    public async Task TC_REP_R145_01_An_app_introduces_itself_and_connects_under_the_name_on_our_list(string address, string name, string title)
    {
        using var api = new Connector();

        var registered = await api.RegisterAsync(address);

        Assert.Multiple(() =>
        {
            Assert.That(registered.Status, Is.EqualTo(HttpStatusCode.Created), registered.Body);
            Assert.That(registered.NoStore, Is.True);
            Assert.That((string?)registered.Json["client_id"], Is.EqualTo(name));
            Assert.That((string?)registered.Json["redirect_uris"]![0], Is.EqualTo(address));
            Assert.That((string?)registered.Json["token_endpoint_auth_method"], Is.EqualTo("none"));
            Assert.That(registered.Json.ContainsKey("client_secret"), Is.False);
        });
        // REP-R146, REP-R150: introducing itself gave it nothing and left nothing behind.
        Assert.That(await CountAsync("identity.app_connection_keys") + await CountAsync("identity.app_connections"), Is.Zero);

        var flow = new Flow { ClientId = name, Redirect = address };
        var request = await api.AuthorizeAsync(flow);
        // REP-R149: the name on our list, not the one the app gave ("Totally ChatGPT").
        Assert.That((string?)(await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + request)).Json["app"], Is.EqualTo(title));
        var back = await api.AllowAsync(Super, request);
        Assert.That(back.Address, Is.EqualTo(address));
        var keys = await api.ExchangeAsync(flow, back.Code);

        Assert.That(await api.ConnectorAsync(keys.Access), Is.EqualTo((HttpStatusCode.OK, $"{Super} {name}")));
        var mine = (await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps")).Json["apps"]!.AsArray();
        Assert.That((string?)mine.Single()!["app"], Is.EqualTo(title));
    }

    [TestCase("""{"redirect_uris":["https://stranger.invalid/cb"],"client_name":"ChatGPT"}""", "invalid_redirect_uri")]
    [TestCase("""{"redirect_uris":["https://chatgpt.com/connector_platform_oauth_redirect","https://stranger.invalid/cb"]}""", "invalid_redirect_uri")]
    [TestCase("""{"redirect_uris":[]}""", "invalid_redirect_uri")]
    [TestCase("""{"redirect_uris":"https://claude.ai/api/mcp/auth_callback"}""", "invalid_redirect_uri")]
    [TestCase("""{"redirect_uris":[7]}""", "invalid_redirect_uri")]
    [TestCase("""{"client_name":"ChatGPT"}""", "invalid_redirect_uri")]
    [TestCase("""["https://claude.ai/api/mcp/auth_callback"]""", "invalid_client_metadata")]
    [TestCase("""{"redirect_uris":["\ud800"]}""", "invalid_redirect_uri")]
    [TestCase("not json", "invalid_client_metadata")]
    [TestCase("", "invalid_client_metadata")]
    public async Task TC_REP_R148_02_An_app_with_an_address_off_the_list_is_not_registered(string body, string error)
    {
        using var api = new Connector();

        var reply = await api.RegisterBodyAsync(body);

        Assert.That((reply.Status, (string?)reply.Json["error"]), Is.EqualTo((HttpStatusCode.BadRequest, error)));
        Assert.That(api.Logs.Any(l => l.Contains("https://stranger.invalid/cb", StringComparison.Ordinal)), Is.EqualTo(body.Contains("stranger", StringComparison.Ordinal)));
    }

    [Test]
    public async Task TC_REP_R148_02_A_registration_longer_than_any_real_one_is_refused()
    {
        using var api = new Connector();

        var reply = await api.RegisterBodyAsync("{\"redirect_uris\":[\"" + Flow.Gemini + "\"],\"x\":\"" + new string('a', 20000) + "\"}");

        Assert.That((reply.Status, (string?)reply.Json["error"]), Is.EqualTo((HttpStatusCode.BadRequest, "invalid_client_metadata")));
    }

    [Test]
    public async Task TC_REP_R151_01_One_address_that_introduces_apps_too_often_is_refused_for_a_while()
    {
        using var api = new Connector();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 50; i++)
        {
            statuses.Add((await api.RegisterAsync(Flow.Gemini)).Status);
        }

        Assert.That((statuses[0], statuses[^1]), Is.EqualTo((HttpStatusCode.Created, HttpStatusCode.TooManyRequests)));
    }

    [Test]
    public async Task TC_REP_R147_01_A_code_or_renewal_key_of_one_app_is_refused_for_another()
    {
        using var api = new Connector();
        var gemini = new Flow { ClientId = "gemini", Redirect = Flow.Gemini };
        var code = (await api.AllowAsync(Super, await api.AuthorizeAsync(gemini))).Code;
        Assert.That((await api.ExchangeAsync(gemini, code, clientId: "local-app")).Error, Is.EqualTo("invalid_grant"));
        var keys = await api.ExchangeAsync(gemini, code);

        Assert.That((await api.RenewAsync(keys.Renewal, "local-app")).Error, Is.EqualTo("invalid_grant"));
    }

    [Test]
    public async Task Gemini_keeps_its_renewal_key_and_its_connection()
    {
        using var api = new Connector();
        var flow = new Flow { ClientId = "gemini", Redirect = Flow.Gemini };
        var first = await api.ExchangeAsync(flow, (await api.AllowAsync(Super, await api.AuthorizeAsync(flow))).Code);

        // Google asks for the same key back on each renewal and sends it for as long as the connection lives.
        var second = await api.RenewAsync(first.Renewal, "gemini");
        await TestDatabase.ExecuteAsync("update identity.app_connection_keys set expires_at = expires_at - interval '89 days', used_at = used_at - interval '61 seconds' where kind = 'renewal'");
        var third = await api.RenewAsync(first.Renewal, "gemini");

        Assert.That((second.Renewal, third.Renewal), Is.EqualTo((first.Renewal, first.Renewal)));
        Assert.That((await api.ConnectorAsync(third.Access)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await CountAsync("identity.app_connection_keys", "kind = 'renewal'"), Is.EqualTo(1));
        Assert.That(await CountAsync("identity.app_connection_keys", "kind = 'renewal' and expires_at > now() + interval '89 days'"), Is.EqualTo(1), "it lasts 90 days from its last use");

        var id = (int)(await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps")).Json["apps"]![0]!["id"]!;
        await api.MemberAsync(Super, HttpMethod.Delete, $"/connected-apps/{id}");
        Assert.That((await api.RenewAsync(first.Renewal, "gemini")).Error, Is.EqualTo("invalid_grant"));
    }

    [Test]
    public async Task Last_use_is_written_at_most_once_a_minute()
    {
        using var api = new Connector();
        var keys = await api.ConnectAsync(Super);
        const string LastUsed = "select last_used_at::text from identity.app_connections";

        await api.ConnectorAsync(keys.Access);
        var first = await TextOfAsync(LastUsed);
        await api.ConnectorAsync(keys.Access);

        Assert.That(first, Is.Not.Empty);
        Assert.That(await TextOfAsync(LastUsed), Is.EqualTo(first));

        await TestDatabase.ExecuteAsync("update identity.app_connections set last_used_at = now() - interval '2 minutes'");
        var old = await TextOfAsync(LastUsed);
        await api.ConnectorAsync(keys.Access);
        Assert.That(await TextOfAsync(LastUsed), Is.Not.EqualTo(old));
    }

    [Test]
    public async Task No_route_of_the_connector_needs_two_database_connections_at_once()
    {
        using var api = new Connector(onePooledConnection: true);

        var keys = await api.ConnectAsync(Admin);
        var renewed = await api.RenewAsync(keys.Renewal);
        var request = await api.AuthorizeAsync(new Flow());

        Assert.That((await api.ConnectorAsync(renewed.Access)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/connected-apps/requests/" + request)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await api.MemberAsync(Super, HttpMethod.Post, $"/connected-apps/requests/{request}/refuse")).Status, Is.EqualTo(HttpStatusCode.OK));
        var listed = (await api.MemberAsync(Admin, HttpMethod.Get, "/connected-apps")).Json["apps"]!.AsArray();
        Assert.That((await api.MemberAsync(Super, HttpMethod.Get, "/admin/connected-apps")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await api.MemberAsync(Admin, HttpMethod.Delete, "/connected-apps/" + (int)listed[0]!["id"]!)).Status, Is.EqualTo(HttpStatusCode.NoContent));
    }

    private static Task<long> CountAsync(string table, string where = "true") => MembershipTestKit.CountAsync(table, where);

    private static async Task<string> TextOfAsync(string query) =>
        await TestDatabase.ScalarAsync<string>($"select coalesce(string_agg(q.v, E'\\n'), '') from ({query}) q(v)", TestDatabase.OwnerConnection);

    // docs/specs/initial-build/operations.csv: method, path, domain, auth kind, state.
    private static IEnumerable<(string Method, string Path, string Auth)> CatalogRoutes() =>
        File.ReadAllLines(System.IO.Path.Combine(TestDatabase.RepoRoot(), "docs", "specs", "initial-build", "operations.csv"))
            .Skip(1)
            .Where(line => line.Length > 0)
            .Select(line => line.Split(','))
            .Select(f => (f[0], System.Text.RegularExpressions.Regex.Replace(f[1], @"\{[^}/]+\}", "1"), f[3]));

    /// <summary>One sign-in as an AI app makes it: its PKCE verifier and where it wants to return.</summary>
    private sealed record Flow
    {
        public const string ClaudeCode = "https://claude.ai/oauth/claude-code-client-metadata";
        public const string ChatGpt = "https://chatgpt.com/oauth/client.json";
        public const string Gemini = "https://oauth-redirect.googleusercontent.com/r/user_bound_custom-mcp-52daa21ec0e98956d5f21956";

        public string ClientId { get; init; } = ClaudeCode;

        public string Verifier { get; } = new('v', 50);

        public string State { get; init; } = "state-1";

        public string Redirect { get; init; } = "http://localhost:53101/callback";

        public string AuthorizePath(string? clientId = null, string? redirect = null, (string Name, string Value)? replace = null)
        {
            var query = new Dictionary<string, string>
            {
                ["response_type"] = "code",
                ["client_id"] = clientId ?? ClientId,
                ["redirect_uri"] = redirect ?? Redirect,
                ["code_challenge"] = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
                ["code_challenge_method"] = "S256",
                ["state"] = State,
                ["scope"] = "reports",
            };
            if (replace is var (name, value))
            {
                query[name] = value;
            }

            return "/oauth/authorize?" + string.Join('&', query.Select(p => p.Key + "=" + Uri.EscapeDataString(p.Value)));
        }
    }

    /// <summary>The address a sign-in returns to, taken apart.</summary>
    private sealed class Back(string location)
    {
        private readonly System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(new Uri(location).Query);

        public string Address => location.Split('?')[0];

        public string Code => query["code"] ?? string.Empty;

        public string? Error => query["error"];

        public string? State => query["state"];

        public string? Issuer => query["iss"];
    }

    private sealed record Reply(HttpStatusCode Status, string Body, string? Location = null, bool NoStore = false, string? Challenge = null)
    {
        public JsonObject Json => JsonNode.Parse(Body)!.AsObject();

        public string? Error => Status == HttpStatusCode.OK ? null : (string?)Json["error"];

        public string Access => (string)Json["access_token"]!;

        public string Renewal => (string)Json["refresh_token"]!;
    }

    private sealed class Connector : IDisposable
    {
        public const string Url = "https://api.example.test";
        public const string Web = "https://app.example.test";

        private readonly WebApplicationFactory<Program> factory;
        private readonly HttpClient client;
        private readonly Lines logs = new();

        public Connector(string users = "all", bool realSignIn = false, bool onePooledConnection = false)
        {
            var host = realSignIn ? RealSignIn() : TestApi.Create();
            factory = host.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("TSR_CONNECTOR_URL", Url);
                builder.UseSetting("TSR_CONNECTOR_WEB_URL", Web);
                builder.UseSetting("TSR_CONNECTOR_USERS", users);
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<IStartupFilter, TestConnectorEndpoint>();
                    services.AddSingleton<ILoggerProvider>(logs);
                    services.AddSingleton<IFirebaseAccounts>(new RecordingFirebase());
                    if (onePooledConnection)
                    {
                        services.AddSingleton<NpgsqlDataSource>(OneConnection);
                    }
                });
            });
            client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        }

        public IEnumerable<string> Logs => logs.All;

        public Task<Reply> GetAsync(string path) => SendAsync(new HttpRequestMessage(HttpMethod.Get, path));

        public async Task<string> AuthorizeAsync(Flow flow)
        {
            var reply = await GetAsync(flow.AuthorizePath());
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Redirect), reply.Body);
            var start = Web + "/#/connect?request=";
            Assert.That(reply.Location, Does.StartWith(start));
            return reply.Location![start.Length..];
        }

        public Task<Reply> MemberAsync(int token, HttpMethod method, string path)
        {
            var request = new HttpRequestMessage(method, path);
            foreach (var (name, value) in TestApi.SignedInAs("uid-" + token, MembershipTestKit.EmailOf(token)))
            {
                request.Headers.Add(name, value);
            }

            return SendAsync(request);
        }

        public async Task<Back> AllowAsync(int token, string request)
        {
            var reply = await MemberAsync(token, HttpMethod.Post, $"/connected-apps/requests/{request}/allow");
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
            return new Back((string)reply.Json["redirect"]!);
        }

        public async Task<Reply> ConnectAsync(int token)
        {
            var flow = new Flow();
            var back = await AllowAsync(token, await AuthorizeAsync(flow));
            var keys = await ExchangeAsync(flow, back.Code);
            Assert.That(keys.Status, Is.EqualTo(HttpStatusCode.OK), keys.Body);
            return keys;
        }

        public Task<Reply> ExchangeAsync(Flow flow, string code, string? verifier = null, string? clientId = null, string? redirect = null, string? resource = null)
        {
            var form = new List<(string, string)>
            {
                ("grant_type", "authorization_code"), ("code", code), ("code_verifier", verifier ?? flow.Verifier),
                ("client_id", clientId ?? flow.ClientId), ("redirect_uri", redirect ?? flow.Redirect),
            };
            if (resource is not null)
            {
                form.Add(("resource", resource));
            }

            return TokenAsync([.. form]);
        }

        public Task<Reply> RenewAsync(string renewal, string clientId = Flow.ClaudeCode) =>
            TokenAsync(("grant_type", "refresh_token"), ("refresh_token", renewal), ("client_id", clientId));

        /// <summary>An app introduces itself (RFC 7591), under a name nobody should believe.</summary>
        public Task<Reply> RegisterAsync(string address) =>
            RegisterBodyAsync(new JsonObject { ["client_name"] = "Totally ChatGPT", ["redirect_uris"] = new JsonArray(address) }.ToJsonString());

        public Task<Reply> RegisterBodyAsync(string body) =>
            SendAsync(new HttpRequestMessage(HttpMethod.Post, "/oauth/register") { Content = new StringContent(body, Encoding.UTF8, "application/json") });

        public Task<Reply> TokenAsync(params (string Name, string Value)[] form) => SendAsync(TokenRequest(form));

        /// <summary>As <see cref="TokenAsync"/>, with <c>name:secret</c> in a Basic header.</summary>
        public Task<Reply> BasicTokenAsync(string credentials, params (string Name, string Value)[] form) =>
            HeaderTokenAsync("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)), form);

        public Task<Reply> HeaderTokenAsync(string scheme, string value, params (string Name, string Value)[] form)
        {
            var request = TokenRequest(form);
            request.Headers.Authorization = new AuthenticationHeaderValue(scheme, value);
            return SendAsync(request);
        }

        public Task<Reply> BearerAsync(HttpMethod method, string path, string? key)
        {
            var request = new HttpRequestMessage(method, path);
            if (key is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            }

            return SendAsync(request);
        }

        public async Task<(HttpStatusCode Status, string Body)> ConnectorAsync(string key)
        {
            var reply = await BearerAsync(HttpMethod.Post, "/connector-test", key);
            return (reply.Status, reply.Body);
        }

        public void Dispose()
        {
            client.Dispose();
            factory.Dispose();
        }

        private static HttpRequestMessage TokenRequest((string Name, string Value)[] form) =>
            new(HttpMethod.Post, "/oauth/token") { Content = new FormUrlEncodedContent(form.Select(f => new KeyValuePair<string, string>(f.Name, f.Value))) };

        private async Task<Reply> SendAsync(HttpRequestMessage request)
        {
            using (request)
            {
                using var response = await client.SendAsync(request);
                return new Reply(
                    response.StatusCode,
                    await response.Content.ReadAsStringAsync(),
                    response.Headers.Location?.OriginalString,
                    response.Headers.CacheControl?.NoStore ?? false,
                    response.Headers.WwwAuthenticate.ToString());
            }
        }

        private static WebApplicationFactory<Program> RealSignIn() =>
            new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("TSR_DB", TestDatabase.AppConnection);
                builder.UseSetting("TSR_FIREBASE_PROJECT_ID", "demo-tsr-test");
                builder.UseSetting("TSR_AUTH_EMULATOR_HOST", "localhost:9099");
                builder.UseSetting("TSR_GOTENBERG_URL", "http://gotenberg.invalid:3000");
                builder.UseSetting("TSR_YOUTUBE_CHANNEL_ID", string.Empty);
                builder.UseSetting("TSR_EVENT_CALENDAR_URL", string.Empty);
            });

        // The shared source's settings with a pool of one, as IdentityPoolTests.
        private static NpgsqlDataSource OneConnection(IServiceProvider services)
        {
            var connection = new NpgsqlConnectionStringBuilder(services.GetRequiredService<DbSettings>().ConnectionString) { Pooling = true, MaxPoolSize = 1, Timeout = 5, CommandTimeout = 5 };
            return new NpgsqlSlimDataSourceBuilder(connection.ConnectionString).EnableArrays().EnableTransportSecurity().Build();
        }
    }

    /// <summary>Stands for /mcp: an endpoint marked as the connector's, that answers who called and with which app.</summary>
    private sealed class TestConnectorEndpoint : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, run) =>
            {
                if (context.Request.Path == "/connector-test")
                {
                    context.SetEndpoint(new Endpoint(
                        called => called.Response.WriteAsync(called.GetCaller()!.Token + " " + called.GetConnectedApp()),
                        new EndpointMetadataCollection(new ConnectionRoute()),
                        "connector-test"));
                }

                return run(context);
            });
            next(app);
        };
    }

    private sealed class Lines : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> lines = new();

        public IEnumerable<string> All => lines;

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
