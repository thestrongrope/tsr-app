using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace Tsr.Identity.Api.Tests;

/// <summary>The three TSR_CONNECTOR_ settings: nobody named is off, and anything half set or mistyped stops the start.</summary>
public sealed class ConnectorSettingsTests
{
    private const string Url = "https://api.example.org";
    private const string Web = "https://app.example.org";

    [Test]
    public void Nothing_set_is_off() => Assert.That(Create().On, Is.False);

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" , ")]
    public void Addresses_with_nobody_named_are_off(string? users) => Assert.That(Create(Url, Web, users).On, Is.False);

    [Test]
    public void People_and_both_addresses_are_on()
    {
        var settings = Create(Url, Web, "7, 9");

        Assert.Multiple(() =>
        {
            Assert.That(settings.On, Is.True);
            Assert.That(settings.Resource, Is.EqualTo("https://api.example.org/mcp"));
            Assert.That(settings.WebUrl, Is.EqualTo(Web));
            Assert.That(settings.MayUse(7), Is.True);
            Assert.That(settings.MayUse(8), Is.False);
        });
    }

    [Test]
    public void All_lets_every_member_through()
    {
        var settings = Create(Url, Web, "all");

        Assert.That((settings.On, settings.MayUse(12345)), Is.EqualTo((true, true)));
    }

    [TestCase(null, Web, "7", "TSR_CONNECTOR_URL")]
    [TestCase(Url, null, "7", "TSR_CONNECTOR_WEB_URL")]
    [TestCase("api.example.org", Web, "7", "TSR_CONNECTOR_URL")]
    [TestCase("http://api.example.org", Web, "7", "TSR_CONNECTOR_URL")]
    [TestCase("https://api.example.org/", Web, "7", "TSR_CONNECTOR_URL")]
    [TestCase(Url, "https://app.example.org?x=1", "7", "TSR_CONNECTOR_WEB_URL")]
    [TestCase(Url, Web, "7,abc", "TSR_CONNECTOR_USERS")]
    [TestCase(Url, Web, "0", "TSR_CONNECTOR_USERS")]
    [TestCase(Url, Web, "all,7", "TSR_CONNECTOR_USERS")]
    public void A_half_set_or_mistyped_setting_stops_the_start(string? url, string? web, string? users, string named)
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => Create(url, web, users));

        Assert.That(thrown!.Message, Does.Contain(named));
    }

    [TestCase("http://localhost:8105")]
    [TestCase("http://127.0.0.1:8105")]
    public void A_local_address_may_be_http(string url) => Assert.That(Create(url, url, "all").On, Is.True);

    private static ConnectorSettings Create(string? url = null, string? web = null, string? users = null) =>
        ConnectorSettings.Create(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TSR_CONNECTOR_URL"] = url,
            ["TSR_CONNECTOR_WEB_URL"] = web,
            ["TSR_CONNECTOR_USERS"] = users,
        }).Build());
}
