using NUnit.Framework;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Tests;

/// <summary>The list of apps (REP-R147): an app is known by where its sign-in returns to, compared whole, except the port of the person's own computer.</summary>
public sealed class ConnectedAppsTests
{
    private const string Relay = "https://oauth-redirect.googleusercontent.com";
    private const string Custom = "user_bound_custom-mcp-52daa21ec0e98956d5f21956";

    [TestCase("claude-code", "http://localhost/callback")]
    [TestCase("claude-code", "http://localhost:53101/callback")]
    [TestCase("claude-code", "http://127.0.0.1:8/callback")]
    [TestCase("claude", "https://claude.ai/api/mcp/auth_callback")]
    [TestCase("chatgpt", "https://chatgpt.com/connector_platform_oauth_redirect")]
    [TestCase("gemini", Relay + "/r/" + Custom)]
    [TestCase("gemini", Relay + "/a/" + Custom)]
    [TestCase("gemini", "https://oauth-redirect-sandbox.googleusercontent.com/r/" + Custom)]
    [TestCase("gemini", "https://oauth-redirect-test.googleusercontent.com/a/" + Custom)]
    [TestCase("grok", "https://grok.com/connectors-oauth-exchange-code/")]
    [TestCase("meta-ai", "https://agent.meta.ai/api/hatch/oauth/callback")]
    [TestCase("local-app", "http://localhost:1455/auth/callback")]
    [TestCase("local-app", "http://[::1]:1455/")]
    public void A_listed_return_address_is_accepted(string app, string redirect) => Assert.That(Named(app).Allows(redirect), Is.True);

    [TestCase("claude-code", "http://localhost/callback/")]
    [TestCase("claude-code", "http://localhost/Callback")]
    [TestCase("claude-code", "https://localhost/callback")]
    [TestCase("claude-code", "http://localhost:53101/callback?x=1")]
    [TestCase("claude-code", "")]
    [TestCase("claude", "https://claude.ai:443/api/mcp/auth_callback")]
    [TestCase("claude", "https://claude.ai/api/mcp/auth_callback/")]
    [TestCase("chatgpt", "https://claude.ai/api/mcp/auth_callback")]
    [TestCase("chatgpt", "https://chatgpt.com/connector/oauth/abc")]
    // Any Google developer has an address on this site: only the ones of Gemini's custom apps count.
    [TestCase("gemini", Relay + "/r/some-developers-project")]
    [TestCase("gemini", Relay + "/r/x/" + Custom)]
    [TestCase("gemini", Relay + "/r/" + Custom + "/../other")]
    [TestCase("gemini", Relay + "/r/" + Custom + "?x=1")]
    [TestCase("gemini", Relay + "/r/" + Custom + "#x")]
    [TestCase("gemini", Relay + "/r/" + Custom + "\n")]
    [TestCase("gemini", Relay + ":443/r/" + Custom)]
    [TestCase("gemini", Relay + ".example.org/r/" + Custom)]
    [TestCase("gemini", "https://x@oauth-redirect.googleusercontent.com/r/" + Custom)]
    [TestCase("gemini", "https://oauth-redirectXgoogleusercontent.com/r/" + Custom)]
    [TestCase("gemini", "http://oauth-redirect.googleusercontent.com/r/" + Custom)]
    [TestCase("grok", "https://grok.com/connectors-oauth-exchange-code")]
    [TestCase("grok", "https://grok.com.example.org/connectors-oauth-exchange-code/")]
    [TestCase("local-app", "http://localhost.example.org/callback")]
    [TestCase("local-app", "http://localhost:80@example.org/callback")]
    [TestCase("local-app", "http://localhost\\@example.org/callback")]
    [TestCase("local-app", "http://localhost:1455")]
    [TestCase("local-app", "http://localhost:1455/callback?x=1")]
    [TestCase("local-app", "http://localhost:1455/callback#x")]
    [TestCase("local-app", "http://192.168.1.5:1455/callback")]
    [TestCase("local-app", "myapp://callback")]
    public void Any_other_return_address_is_refused(string app, string redirect) => Assert.That(Named(app).Allows(redirect), Is.False);

    [TestCase("https://claude.ai/oauth/claude-code-client-metadata", "claude-code")]
    [TestCase("https://claude.ai/oauth/mcp-oauth-client-metadata", "claude")]
    [TestCase("https://chatgpt.com/oauth/client.json", "chatgpt")]
    [TestCase("chatgpt", "chatgpt")]
    [TestCase("gemini", "gemini")]
    [TestCase("https://stranger.invalid/client", null)]
    [TestCase("", null)]
    public void An_app_names_itself_by_its_published_address_or_the_name_it_was_given(string clientId, string? app) =>
        Assert.That(ConnectedApps.ByClientId(clientId)?.Name, Is.EqualTo(app));

    [Test]
    public void An_app_on_this_computer_is_never_taken_for_Claude_Code() =>
        Assert.That(ConnectedApps.ByReturnAddresses(["http://localhost:3118/callback"])?.Name, Is.EqualTo("local-app"));

    [Test]
    public void Every_return_address_must_be_the_same_app_s()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ConnectedApps.ByReturnAddresses([Relay + "/r/" + Custom, Relay + "/a/" + Custom])?.Name, Is.EqualTo("gemini"));
            Assert.That(ConnectedApps.ByReturnAddresses([Relay + "/r/" + Custom, "https://stranger.invalid/x"]), Is.Null);
            Assert.That(ConnectedApps.ByReturnAddresses(["https://claude.ai/api/mcp/auth_callback", "http://localhost/callback"]), Is.Null);
            Assert.That(ConnectedApps.ByReturnAddresses([]), Is.Null);
        });
    }

    [Test]
    public void Every_app_has_a_name_for_people_and_fits_its_column()
    {
        Assert.That(ConnectedApps.All.Where(a => ConnectedAppTitles.Of(a.Name) == a.Name || a.Name.Length > 20), Is.Empty);
    }

    private static ConnectedApp Named(string name) => ConnectedApps.All.Single(a => a.Name == name);
}
