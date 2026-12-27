using NUnit.Framework;

namespace Tsr.Assessment.Api.Features.ManageList;

public sealed class ManageListSearchTests
{
    [TestCase(null)]
    [TestCase("")]
    [TestCase("  \t ")]
    public void A_missing_or_blank_search_lists_every_quiz(string? raw) =>
        Assert.That(ManageListSlice.SearchText(raw, "SM2"), Is.Null);

    [Test]
    public void The_text_is_trimmed_and_loses_the_NUL_that_PostgreSQL_cannot_hold() =>
        Assert.That(ManageListSlice.SearchText("  Wu\0du ", "SM2"), Is.EqualTo("Wudu"));

    [TestCase("SM2")]
    [TestCase(" sm2 ")]
    public void The_whole_class_code_lists_every_quiz_of_the_class(string raw) =>
        Assert.That(ManageListSlice.SearchText(raw, "SM2"), Is.Null);

    [TestCase("SM")]
    [TestCase("2")]
    public void A_part_of_the_class_code_is_searched_as_text(string raw) =>
        Assert.That(ManageListSlice.SearchText(raw, "SM2"), Is.EqualTo(raw));
}
