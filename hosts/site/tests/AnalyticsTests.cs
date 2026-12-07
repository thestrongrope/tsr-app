using NUnit.Framework;
using Tsr.Shared.Site;

namespace Tsr.Host.Site.Tests;

/// <summary>
/// Google Analytics, as tsr-web's app/layout.tsx loads it on every page: the tag is written only when the build is given a
/// measurement ID (TSR_SITE_GA_ID), so a test stack or a local build reports no visit.
/// </summary>
public sealed class AnalyticsTests
{
    private const string Id = "G-TEST123456";
    private const string Loader = "<script async src=\"https://www.googletagmanager.com/gtag/js?id=G-TEST123456\"></script>";
    private const string Config = "gtag('config','G-TEST123456');";

    private static readonly SitePage Page = new("/404/", "A page", typeof(NotFoundPage), new Dictionary<string, object?>());

    [Test]
    public async Task A_page_built_with_a_measurement_id_loads_the_tag()
    {
        var html = await SiteBuilder.RenderAsync(Page, [], Id);

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Contain(Loader));
            Assert.That(html, Does.Contain(Config));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public async Task A_page_built_without_a_measurement_id_loads_no_tag(string? setting)
    {
        var html = await SiteBuilder.RenderAsync(Page, [], setting);

        Assert.Multiple(() =>
        {
            Assert.That(html, Does.Not.Contain("googletagmanager"));
            Assert.That(html, Does.Not.Contain("gtag("));
        });
    }

    [Test]
    public async Task The_not_found_page_loads_the_tag_too()
    {
        var root = Directory.CreateTempSubdirectory("tsr-site-test-").FullName;

        await SiteBuilder.WriteNotFoundAsync(root, [], Id, CancellationToken.None);

        Assert.That(await File.ReadAllTextAsync(Path.Combine(root, "404.html")), Does.Contain(Loader));
        Directory.Delete(root, recursive: true);
    }

    // The ID is written into a script, so anything that is not a measurement ID stops the build.
    [TestCase("UA-12345-1")]
    [TestCase("G-abc")]
    [TestCase("G-")]
    [TestCase("G-ABC');alert(1);//")]
    [TestCase("G-ABC\"><script>")]
    public void A_setting_that_is_not_a_measurement_id_stops_the_build(string setting)
    {
        Assert.That(() => SiteBuilder.AnalyticsId(setting), Throws.TypeOf<SiteBuildException>());
    }

    [Test]
    public void The_production_stack_names_the_measurement_id_of_the_present_site()
    {
        var stack = File.ReadAllText(Path.Combine(RepoRoot(), "docker-compose.yml"));

        Assert.That(stack, Does.Contain("TSR_SITE_GA_ID: \"G-7Z8GKNR2MB\""));
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TsrApp.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("TsrApp.slnx was not found above the test folder.");
    }
}
