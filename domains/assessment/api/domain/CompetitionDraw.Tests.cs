using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

public sealed class CompetitionDrawTests
{
    private sealed class First : IQuizRandom
    {
        public int Next(int maxExclusive) => 0;
    }

    private static readonly Entrant[] Entrants =
    [
        new(1, Passed: true, Member: true, ExcludedCountry: false, LeftOut: false),
        new(2, Passed: false, Member: true, ExcludedCountry: false, LeftOut: false),
        new(3, Passed: true, Member: false, ExcludedCountry: false, LeftOut: false),
        new(4, Passed: true, Member: true, ExcludedCountry: true, LeftOut: false),
        new(5, Passed: true, Member: true, ExcludedCountry: false, LeftOut: true),
        new(6, Passed: true, Member: true, ExcludedCountry: false, LeftOut: false),
        new(7, Passed: true, Member: true, ExcludedCountry: false, LeftOut: false),
        new(8, Passed: true, Member: true, ExcludedCountry: false, LeftOut: false),
    ];

    private static readonly int[] Counts = [1, 2];
    private static readonly int[] CanWin = [1, 7, 8];
    private static readonly int[] Second = [2];
    private static readonly int[] SecondAndFirst = [2, 1];

    [TestCase(true)]
    [TestCase(false)]
    public void Five_hundred_draws_never_take_one_who_cannot_win_and_nobody_twice(bool fixedRandom)
    {
        IQuizRandom random = fixedRandom ? new First() : new CryptoQuizRandom();
        for (var i = 0; i < 500; i++)
        {
            var drawn = CompetitionDraw.Draw(Counts, [new Place(1, 1, 6)], CompetitionDraw.Candidates(Entrants), random);

            Assert.That(drawn.Select(p => p.Token), Is.SubsetOf(CanWin));
            Assert.That(drawn.Select(p => p.Token).Distinct().Count(), Is.EqualTo(drawn.Count));
            Assert.That(drawn.Select(p => (p.Prize, p.Number)), Is.EqualTo((List<(int, int)>)[(2, 1), (2, 2)]), "only the places without a winner");
        }
    }

    [Test]
    public void Too_few_candidates_fill_as_many_places_as_there_are()
    {
        var drawn = CompetitionDraw.Draw(Counts, [], [9], new First());

        Assert.That(drawn, Is.EqualTo((List<Place>)[new(1, 1, 9)]));
    }

    [Test]
    public void The_winners_of_the_newest_episodes_before_the_start_are_recent()
    {
        var start = new DateTimeOffset(2027, 1, 10, 0, 0, 0, TimeSpan.Zero);
        HeldEpisode[] held = [new(start.AddDays(-21), [1]), new(start.AddDays(-14), [2]), new(start.AddDays(-7), []), new(start, [3]), new(start.AddDays(7), [4])];

        Assert.That(RecentWinners.Of(held, start, 2), Is.EquivalentTo(Second), "an episode without winners counts");
        Assert.That(RecentWinners.Of(held, start, 3), Is.EquivalentTo(SecondAndFirst));
        Assert.That(RecentWinners.Of(held, start, 0), Is.Empty);
    }
}
