using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using Tsr.Platform.Api.Domain;

namespace Tsr.Platform.Api.Tests.Domain;

/// <summary>
/// The catalog production serves (domains/platform/app_versions.json, copied into the API image). A bad catalog fails open,
/// so a mistake in the file would silently lift the forced upgrade: these checks are what stops that before a deploy.
/// </summary>
public sealed class AppCatalogProductionTests
{
    private static byte[] File([CallerFilePath] string here = "") =>
        System.IO.File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "app_versions.json"));

    [Test]
    public void The_production_catalog_is_read_whole()
    {
        var bytes = File();
        using var catalog = AppCatalog.Decode(bytes, NullLogger.Instance);
        Assert.That(catalog, Is.Not.Null, "the file does not decode: the version check would allow every build");

        var written = JsonDocument.Parse(bytes).RootElement.GetProperty("releases").GetArrayLength();
        var read = AppCatalog.Releases(catalog, NullLogger.Instance).Count;
        Assert.That(read, Is.EqualTo(written), "a release entry is not valid and would be dropped");
    }

    [Test]
    public void Every_audience_is_a_word_the_app_knows_and_list_only_stands_alone()
    {
        string[] known = ["everyone", "students", "parents", "teachers", "coordinators", "admins", "list-only"];
        using var catalog = AppCatalog.Decode(File(), NullLogger.Instance);
        var labels = AppCatalog.Releases(catalog, NullLogger.Instance)
            .SelectMany(release => release!["audiences"]!.AsArray())
            .Select(words => words!.AsArray().Select(word => word!.GetValue<string>()).ToArray())
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(labels.SelectMany(words => words), Is.SubsetOf(known), "an unknown word prompts everyone");
            Assert.That(labels.Where(words => words.Contains("list-only")), Has.All.Length.EqualTo(1));
        });
    }

    [TestCase("android")]
    [TestCase("ios")]
    public void Each_platform_has_a_real_minimum_and_a_recommended_build_with_its_release(string platform)
    {
        using var catalog = AppCatalog.Decode(File(), NullLogger.Instance);
        var block = AppCatalog.VersionPayload(catalog, NullLogger.Instance)[platform]!.AsObject();
        var minimum = block["minimumBuild"]!.GetValue<long>();
        var recommended = block["recommendedBuild"]!.GetValue<long>();

        Assert.Multiple(() =>
        {
            Assert.That(minimum, Is.GreaterThan(1), "1 is the fallback: the platform's entry was not read");
            Assert.That(recommended, Is.GreaterThanOrEqualTo(minimum));
            Assert.That(block["storeUrl"]!.GetValue<string>(), Does.StartWith("https://"));
            Assert.That(block["latest"], Is.InstanceOf<JsonObject>(), "no release names the recommended build, so the update offer has no notes");
        });
    }
}
