using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

/// <summary>The join link of a class (the Copy Link a teacher circulates): on the web app's address when the deployment names one, else on the public base, else none.</summary>
public sealed class ClassCardsJoinUrlTests
{
    private static IConfiguration Settings(params (string Key, string Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(pairs.ToDictionary(p => p.Key, p => (string?)p.Value)).Build();

    [Test]
    public void With_the_web_app_named_the_join_link_is_on_the_web_app()
    {
        var settings = Settings(("TSR_APP_WEB_BASE", "https://app.example.invalid/"), ("TSR_PUBLIC_WEB_BASE", "https://account.example.invalid"));

        Assert.That(ClassCards.JoinUrl(settings, "julink1"), Is.EqualTo("https://app.example.invalid/join/julink1"));
    }

    [Test]
    public void Without_the_web_app_the_join_link_is_on_the_public_base()
    {
        var settings = Settings(("TSR_PUBLIC_WEB_BASE", "https://account.example.invalid/"));

        Assert.That(ClassCards.JoinUrl(settings, "julink1"), Is.EqualTo("https://account.example.invalid/join/julink1"));
    }

    [Test]
    public void With_neither_setting_or_no_link_there_is_no_join_link()
    {
        Assert.That(ClassCards.JoinUrl(Settings(), "julink1"), Is.Null);
        Assert.That(ClassCards.JoinUrl(Settings(("TSR_APP_WEB_BASE", "https://app.example.invalid")), ""), Is.Null);
    }
}
