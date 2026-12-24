using System.Text.Json;
using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class BirthYearTests
{
    private const int ThisYear = 2026;

    private static bool Read(string body, out BirthYear.Sent sent)
    {
        using var document = JsonDocument.Parse(body);
        var value = document.RootElement.TryGetProperty("birthYear", out var found) ? found : default;
        return BirthYear.TryRead(value, ThisYear, out sent);
    }

    [Test]
    public void A_body_without_the_key_keeps_the_stored_year()
    {
        Assert.That(Read("{}", out var sent), Is.True);
        Assert.That(sent, Is.EqualTo(new BirthYear.Sent(false, null)));
    }

    [TestCase("""{"birthYear": null}""")]
    [TestCase("""{"birthYear": ""}""")]
    public void Null_or_empty_text_clears_the_year(string body)
    {
        Assert.That(Read(body, out var sent), Is.True);
        Assert.That(sent, Is.EqualTo(new BirthYear.Sent(true, null)));
    }

    [TestCase(1900)]
    [TestCase(2014)]
    [TestCase(ThisYear)]
    public void A_whole_number_from_1900_to_the_current_year_is_stored(int year)
    {
        Assert.That(Read($$"""{"birthYear": {{year}}}""", out var sent), Is.True);
        Assert.That(sent, Is.EqualTo(new BirthYear.Sent(true, year)));
    }

    [TestCase("1899")]
    [TestCase("2027")]
    [TestCase("0")]
    [TestCase("-2014")]
    [TestCase("2014.5")]
    [TestCase("99999999999")]
    [TestCase("\"2014\"")]
    [TestCase("\" \"")]
    [TestCase("true")]
    [TestCase("[2014]")]
    [TestCase("{}")]
    public void Anything_else_is_refused(string value) => Assert.That(Read($$"""{"birthYear": {{value}}}""", out _), Is.False);

    [TestCase("1900", 1900)]
    [TestCase("2026", 2026)]
    public void Pasted_text_of_four_digits_in_range_is_a_year(string text, int year)
    {
        Assert.That(BirthYear.TryParse(text, ThisYear, out var parsed), Is.True);
        Assert.That(parsed, Is.EqualTo(year));
    }

    [TestCase("")]
    [TestCase("14")]
    [TestCase("1899")]
    [TestCase("2027")]
    [TestCase("+2014")]
    [TestCase("2014.0")]
    [TestCase("02014")]
    [TestCase("2014, x")]
    public void Other_pasted_text_is_not_a_year(string text) => Assert.That(BirthYear.TryParse(text, ThisYear, out _), Is.False);

    [Test]
    public void The_refusal_names_the_range() => Assert.That(BirthYear.Refusal(ThisYear), Is.EqualTo("The year of birth must be a whole year from 1900 to 2026"));
}
