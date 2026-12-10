using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The settings block of GET /admin/quiz: the winners frame address is passed through only when it is an https address.</summary>
[TestFixture]
internal sealed class QuizOverviewTests
{
    private static JsonNode? FrameOf(JsonObject values) => QuizOverview.Settings(new QuizSettings(values))["winners_frame_url"];

    [Test]
    public void An_https_frame_address_is_passed_through()
    {
        var values = new JsonObject { ["winners_frame_url"] = "https://images.invalid/frame.png" };

        Assert.That(FrameOf(values)!.GetValue<string>(), Is.EqualTo("https://images.invalid/frame.png"));
    }

    [Test]
    public void An_absent_frame_address_is_null() => Assert.That(FrameOf([]), Is.Null);

    [TestCase("")]
    [TestCase("   ")]
    [TestCase("http://images.invalid/frame.png")]
    [TestCase("javascript:alert(1)")]
    [TestCase("//images.invalid/frame.png")]
    [TestCase("frame.png")]
    [TestCase("https://")]
    [TestCase("https://images.invalid/a b.png")]
    public void Any_other_frame_address_is_null(string address)
    {
        var values = new JsonObject { ["winners_frame_url"] = address };

        Assert.That(FrameOf(values), Is.Null);
    }

    [Test]
    public void The_colours_are_still_there() =>
        Assert.That(QuizOverview.Settings(new QuizSettings(new JsonObject { ["color_heading"] = "#112233" }))["colors"]!["heading"]!.GetValue<string>(), Is.EqualTo("#112233"));
}
