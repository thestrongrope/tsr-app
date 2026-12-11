using Microsoft.Extensions.Configuration;
using NUnit.Framework;

namespace Tsr.Shared.Api;

public sealed class ShareLinksTests
{
    private static IConfiguration Settings(params (string Key, string Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(pairs.ToDictionary(p => p.Key, p => (string?)p.Value)).Build();

    [Test]
    public void The_web_app_is_the_base_when_the_deployment_names_it()
    {
        var settings = Settings(("TSR_APP_WEB_BASE", "https://app.example.invalid/"), ("TSR_PUBLIC_WEB_BASE", "https://account.example.invalid"));

        Assert.That(ShareLinks.Base(settings), Is.EqualTo("https://app.example.invalid"));
    }

    [Test]
    public void Without_the_web_app_the_public_base_is_the_base()
    {
        Assert.That(ShareLinks.Base(Settings(("TSR_APP_WEB_BASE", ""), ("TSR_PUBLIC_WEB_BASE", "https://account.example.invalid/"))), Is.EqualTo("https://account.example.invalid"));
    }

    [Test]
    public void With_neither_setting_the_base_is_empty()
    {
        Assert.That(ShareLinks.Base(Settings()), Is.Empty);
    }
}
