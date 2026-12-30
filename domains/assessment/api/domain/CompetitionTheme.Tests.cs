using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

[TestFixture]
public sealed class ThemeCheckTests
{
    private static string? Refused(string? name, string? rules = null) => ThemeCheck.Error(new ThemeInput(1, name, rules));

    [Test]
    public void A_theme_needs_a_name_of_at_most_100_characters_and_takes_up_to_5000_of_rules_text()
    {
        Assert.That(Refused(null), Is.EqualTo("Give the theme a name."));
        Assert.That(Refused("  "), Is.EqualTo("Give the theme a name."));
        Assert.That(Refused(new('a', 101)), Is.EqualTo("The theme name can be at most 100 characters."));
        Assert.That(Refused("a\0b"), Is.EqualTo("The theme name holds a character that cannot be saved."));
        Assert.That(Refused("Kull-e-Iman", new('a', 5001)), Is.EqualTo("The theme's rules text can be at most 5000 characters."));
        Assert.That(Refused(new('a', 100), new('a', 5000)), Is.Null);
    }
}
