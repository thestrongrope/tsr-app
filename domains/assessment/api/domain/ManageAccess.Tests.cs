using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The circulating link of a quiz (the manage list's Copy Link): the web app's address when the deployment names one, else PHP's link.</summary>
public sealed class ManageAccessLinkTests
{
    private static readonly DateTimeOffset Published = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);

    private static IConfiguration Settings(params (string Key, string Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(pairs.ToDictionary(p => p.Key, p => (string?)p.Value)).Build();

    [Test]
    public void With_the_web_app_named_the_link_opens_the_quiz_in_the_web_app()
    {
        var settings = Settings(("TSR_APP_WEB_BASE", "https://app.example.invalid/"), ("TSR_PUBLIC_WEB_BASE", "https://account.example.invalid"));

        Assert.That(ManageAccess.Link(settings, "A2Q1", Published), Is.EqualTo("https://app.example.invalid/mcq/A2Q1"));
    }

    [Test]
    public void Without_the_web_app_the_link_is_on_the_public_base()
    {
        var settings = Settings(("TSR_PUBLIC_WEB_BASE", "https://account.example.invalid/"));

        Assert.That(ManageAccess.Link(settings, "A2Q1", Published), Is.EqualTo("https://account.example.invalid/mcq/A2Q1"));
    }

    [Test]
    public void With_no_setting_the_link_is_on_the_fallback_host()
    {
        Assert.That(ManageAccess.Link(Settings(), "A2Q1", Published), Is.EqualTo("https://account.thestrongrope.com/mcq/A2Q1"));
    }

    [Test]
    public void A_draft_or_a_quiz_with_no_code_has_no_link()
    {
        var settings = Settings(("TSR_APP_WEB_BASE", "https://app.example.invalid"));

        Assert.That(ManageAccess.Link(settings, "A2Q1", null), Is.Null);
        Assert.That(ManageAccess.Link(settings, "", Published), Is.Null);
    }
}
