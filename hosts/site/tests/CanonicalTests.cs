using NUnit.Framework;
using Tsr.Shared.Site;

namespace Tsr.Host.Site.Tests;

/// <summary>
/// The canonical address: the site is served under more than one host name (with and without www, and any trial name), so each
/// page names the one address a search engine should keep. Written only when the build is given the base (TSR_SITE_CANONICAL_BASE),
/// so a test stack or a local build names none.
/// </summary>
public sealed class CanonicalTests
{
    private const string Base = "https://site.example.invalid";

    private static readonly SitePage Article = new("/articles/a-slug/", "A page", typeof(NotFoundPage), new Dictionary<string, object?>());

    [Test]
    public async Task A_page_built_with_a_base_names_its_canonical_address()
    {
        var html = await SiteBuilder.RenderAsync(Article, [], null, Base);

        Assert.That(html, Does.Contain("<link rel=\"canonical\" href=\"https://site.example.invalid/articles/a-slug/\" />"));
    }

    [Test]
    public async Task The_home_page_names_the_base_with_its_slash()
    {
        var home = Article with { Path = "/" };

        var html = await SiteBuilder.RenderAsync(home, [], null, Base);

        Assert.That(html, Does.Contain("<link rel=\"canonical\" href=\"https://site.example.invalid/\" />"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("  ")]
    public async Task A_page_built_without_a_base_names_none(string? setting)
    {
        var html = await SiteBuilder.RenderAsync(Article, [], null, setting);

        Assert.That(html, Does.Not.Contain("canonical"));
    }

    // A page that only sends the reader on is not an address to keep.
    [Test]
    public async Task A_page_that_refreshes_to_another_names_none()
    {
        var forward = Article with { RefreshTo = "/articles/" };

        var html = await SiteBuilder.RenderAsync(forward, [], null, Base);

        Assert.That(html, Does.Not.Contain("canonical"));
    }

    [Test]
    public async Task The_not_found_page_names_none()
    {
        var root = Directory.CreateTempSubdirectory("tsr-site-test-").FullName;

        await SiteBuilder.WriteNotFoundAsync(root, [], null, CancellationToken.None);

        Assert.That(await File.ReadAllTextAsync(Path.Combine(root, "404.html")), Does.Not.Contain("canonical"));
        Directory.Delete(root, recursive: true);
    }

    // The base is written into every page, so anything that is not a plain https origin stops the build.
    [TestCase("http://site.example.invalid")]
    [TestCase("https://site.example.invalid/")]
    [TestCase("https://site.example.invalid/path")]
    [TestCase("site.example.invalid")]
    [TestCase("https://site.example.invalid\"><script>")]
    [TestCase("https://SITE.example.invalid")]
    public void A_base_that_is_not_an_https_origin_stops_the_build(string setting) =>
        Assert.That(() => SiteBuilder.CanonicalBase(setting), Throws.TypeOf<SiteBuildException>());
}
