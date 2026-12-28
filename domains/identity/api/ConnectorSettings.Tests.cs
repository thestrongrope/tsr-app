using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace Tsr.Identity.Api.Tests;

/// <summary>The five TSR_CONNECTOR_ settings: empty is off, and anything half set or mistyped stops the start.</summary>
public sealed class ConnectorSettingsTests
{
    private const string Url = "https://api.example.org";
    private const string Web = "https://app.example.org";

    [Test]
    public void Nothing_set_is_off()
    {
        var settings = Create();

        Assert.Multiple(() =>
        {
            Assert.That(settings.On, Is.False);
            Assert.That(settings.Apps, Is.Empty);
        });
    }

    [Test]
    public void Addresses_without_apps_are_off() => Assert.That(Create(url: Url, web: Web).On, Is.False);

    [Test]
    public void Apps_and_both_addresses_are_on()
    {
        var settings = Create(" claude-code , chatgpt ", Url, Web, "7, 9");

        Assert.Multiple(() =>
        {
            Assert.That(settings.On, Is.True);
            Assert.That(string.Join(" ", settings.Apps.Select(a => a.Name)), Is.EqualTo("claude-code chatgpt"));
            Assert.That(settings.Resource, Is.EqualTo("https://api.example.org/mcp"));
            Assert.That(settings.WebUrl, Is.EqualTo(Web));
            Assert.That(settings.MayUse(7), Is.True);
            Assert.That(settings.MayUse(8), Is.False);
        });
    }

    [Test]
    public void All_lets_every_member_through() => Assert.That(Create("claude-code", Url, Web, "all").MayUse(12345), Is.True);

    [TestCase("claude-code", null, Web, null, "TSR_CONNECTOR_URL")]
    [TestCase("claude-code", Url, null, null, "TSR_CONNECTOR_WEB_URL")]
    [TestCase("claude-desktop", Url, Web, null, "claude-desktop")]
    [TestCase("claude", Url, Web, null, "client_id")]
    [TestCase("claude-code", "api.example.org", Web, null, "TSR_CONNECTOR_URL")]
    [TestCase("claude-code", "http://api.example.org", Web, null, "TSR_CONNECTOR_URL")]
    [TestCase("claude-code", "https://api.example.org/", Web, null, "TSR_CONNECTOR_URL")]
    [TestCase("claude-code", Url, "https://app.example.org?x=1", null, "TSR_CONNECTOR_WEB_URL")]
    [TestCase("claude-code", Url, Web, "7,abc", "TSR_CONNECTOR_USERS")]
    [TestCase("claude-code", Url, Web, "0", "TSR_CONNECTOR_USERS")]
    [TestCase("claude-code", Url, Web, null, "TSR_CONNECTOR_USERS")]
    [TestCase("claude-code", Url, Web, " , ", "TSR_CONNECTOR_USERS")]
    [TestCase("claude-code", Url, Web, "all,7", "TSR_CONNECTOR_USERS")]
    public void A_half_set_or_mistyped_setting_stops_the_start(string apps, string? url, string? web, string? users, string named)
    {
        var thrown = Assert.Throws<InvalidOperationException>(() => Create(apps, url, web, users));

        Assert.That(thrown!.Message, Does.Contain(named));
    }

    [TestCase("http://localhost:8105")]
    [TestCase("http://127.0.0.1:8105")]
    public void A_local_address_may_be_http(string url) => Assert.That(Create("claude-code", url, url, "all").On, Is.True);

    [TestCase(null, false)]
    [TestCase("", false)]
    [TestCase("on", true)]
    [TestCase(" on ", true)]
    public void TC_REP_R119_02_student_data_is_off_unless_on(string? students, bool offered) => Assert.That(Create(students: students).Students, Is.EqualTo(offered));

    [TestCase("off")]
    [TestCase("true")]
    [TestCase("ON")]
    public void TC_REP_R119_03_any_other_word_stops_the_start(string students) =>
        Assert.That(Assert.Throws<InvalidOperationException>(() => Create(students: students))!.Message, Does.Contain("TSR_CONNECTOR_STUDENTS"));

    private static ConnectorSettings Create(string? apps = null, string? url = null, string? web = null, string? users = null, string? students = null) =>
        ConnectorSettings.Create(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TSR_CONNECTOR_APPS"] = apps,
            ["TSR_CONNECTOR_URL"] = url,
            ["TSR_CONNECTOR_WEB_URL"] = web,
            ["TSR_CONNECTOR_USERS"] = users,
            ["TSR_CONNECTOR_STUDENTS"] = students,
        }).Build());
}
