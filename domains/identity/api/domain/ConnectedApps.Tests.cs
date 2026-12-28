using NUnit.Framework;
using Tsr.Identity.Api.Domain;

namespace Tsr.Identity.Api.Tests;

/// <summary>The list of apps and how a return address is compared: exactly, except the port of a loopback address.</summary>
public sealed class ConnectedAppsTests
{
    [TestCase("claude-code", "http://localhost/callback")]
    [TestCase("claude-code", "http://localhost:53101/callback")]
    [TestCase("claude-code", "http://127.0.0.1:8/callback")]
    [TestCase("claude", "https://claude.ai/api/mcp/auth_callback")]
    [TestCase("chatgpt", "https://chatgpt.com/connector_platform_oauth_redirect")]
    public void A_listed_return_address_is_accepted(string app, string redirect) => Assert.That(Named(app).Allows(redirect), Is.True);

    [TestCase("claude-code", "http://localhost/callback/")]
    [TestCase("claude-code", "http://localhost/Callback")]
    [TestCase("claude-code", "https://localhost/callback")]
    [TestCase("claude-code", "http://localhost.example.org/callback")]
    [TestCase("claude-code", "http://localhost:80@example.org/callback")]
    [TestCase("claude-code", "http://localhost:53101/callback?x=1")]
    [TestCase("claude-code", "http://[::1]:53101/callback")]
    [TestCase("claude-code", "")]
    [TestCase("claude", "https://claude.ai:443/api/mcp/auth_callback")]
    [TestCase("chatgpt", "https://claude.ai/api/mcp/auth_callback")]
    public void Any_other_return_address_is_refused(string app, string redirect) => Assert.That(Named(app).Allows(redirect), Is.False);

    [Test]
    public void The_documented_client_ids_are_the_ones_listed()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Named("claude-code").ClientId, Is.EqualTo("https://claude.ai/oauth/claude-code-client-metadata"));
            Assert.That(Named("chatgpt").ClientId, Is.EqualTo("https://chatgpt.com/oauth/client.json"));
            Assert.That(Named("claude").ClientId, Is.Null);
        });
    }

    private static ConnectedApp Named(string name) => ConnectedApps.All.Single(a => a.Name == name);
}
