using NUnit.Framework;

namespace Tsr.Access.Api.Domain;

/// <summary>The rules of teams that need no database: whose side a holder reaches (TC-R7-01), the positions (TC-R3-01) and the name (TC-R1-02).</summary>
public sealed class TeamRulesTests
{
    private static readonly int[] Both = [1, 2];
    private static readonly int[] Gents = [1];
    private static readonly int[] Ladies = [2];

    [Test]
    public void TC_R7_01_each_of_the_four_holders_reaches_exactly_their_sides()
    {
        Assert.That(TeamRules.GendersOf(["all"]), Is.EqualTo(Both));
        Assert.That(TeamRules.GendersOf(["gents"]), Is.EqualTo(Gents));
        Assert.That(TeamRules.GendersOf(["ladies"]), Is.EqualTo(Ladies));
        Assert.That(TeamRules.GendersOf([]), Is.Empty);
        Assert.That(TeamRules.GendersOf(["gents", "ladies"]), Is.EqualTo(Both), "the union of what is held");
        Assert.That(TeamRules.GendersOf(["all", "ladies"]), Is.EqualTo(Both));
    }

    [TestCase("gender")]
    [TestCase("assigned")]
    [TestCase("own")]
    [TestCase("taught")]
    [TestCase("enrolled")]
    [TestCase("self")]
    public void TC_R7_01_no_other_scope_counts(string scope) => Assert.That(TeamRules.GendersOf([scope]), Is.Empty);

    [TestCase("coordinator", true)]
    [TestCase("data_administrator", true)]
    [TestCase("member", true)]
    [TestCase("Member", false)]
    [TestCase("chair", false)]
    [TestCase("", false)]
    public void TC_R3_01_there_are_three_positions(string position, bool known) => Assert.That(TeamRules.IsPosition(position), Is.EqualTo(known));

    [TestCase("  Events  ", "Events")]
    [TestCase("", null)]
    [TestCase("   ", null)]
    [TestCase("a\0b", null)]
    public void TC_R1_02_a_name_is_trimmed_required_and_free_of_NUL(string typed, string? kept) => Assert.That(TeamRules.NameOf(typed), Is.EqualTo(kept));

    [Test]
    public void TC_R1_02_a_name_is_at_most_100_code_points()
    {
        var books = string.Concat(Enumerable.Repeat("\U0001F4D6", 100));

        Assert.That(TeamRules.NameOf(books), Is.EqualTo(books));
        Assert.That(TeamRules.NameOf(new string('a', 101)), Is.Null);
    }
}
