using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

internal sealed class ExtraStudentLinesTests
{
    [Test]
    public void A_line_is_a_name_and_an_optional_mobile_and_the_position_counts_kept_lines()
    {
        var parsed = ExtraStudentLines.Parse("  Ali Khan , 0000011 \r\n\n0\nSara\n");

        Assert.That(parsed.Lines, Is.EqualTo(new[] { new ExtraStudentLines.Line(1, "Ali Khan", "0000011"), new ExtraStudentLines.Line(2, "Sara", string.Empty) }));
        Assert.That(parsed.Errors, Is.Empty);
        Assert.That(parsed.KeptLines, Is.EqualTo(2));
    }

    [Test]
    public void A_line_with_an_empty_name_is_an_error_and_still_uses_up_its_position()
    {
        var parsed = ExtraStudentLines.Parse("First\n, 0000022\nThird");

        Assert.That(parsed.Lines.Select(l => (l.Position, l.Name)), Is.EqualTo(new[] { (1, "First"), (3, "Third") }));
        Assert.That(parsed.Errors.Single(), Is.EqualTo("Empty name skipped"));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" \n \n")]
    public void No_text_has_no_lines(string? text)
    {
        var parsed = ExtraStudentLines.Parse(text);

        Assert.That(parsed.Lines, Is.Empty);
        Assert.That(parsed.KeptLines, Is.EqualTo(0));
    }
}
