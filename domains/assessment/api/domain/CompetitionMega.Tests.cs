using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

public sealed class CompetitionMegaTests
{
    private sealed class Seeded(int seed) : IQuizRandom
    {
        private readonly Random random = new(seed);

        public int Next(int maxExclusive) => random.Next(maxExclusive);
    }

    [Test]
    public void Five_hundred_whole_mega_quizzes_give_nobody_two_daily_prizes_and_no_daily_winner_an_overall_one()
    {
        for (var seed = 0; seed < 500; seed++)
        {
            var random = new Seeded(seed);
            var episodes = 1 + random.Next(7);
            var perDay = 1 + random.Next(3);
            var minimum = 1 + random.Next(episodes);
            var passed = Enumerable.Range(0, episodes).Select(_ => new HashSet<int>()).ToArray();
            var winners = new List<EpisodeWinner>();
            for (var day = 0; day < episodes; day++)
            {
                for (var entry = random.Next(30); entry > 0; entry--)
                {
                    // Late answers to earlier episodes too.
                    passed[random.Next(day + 1)].Add(random.Next(40));
                }

                var drawn = CompetitionMega.Daily(Episodes(passed, day + 1), perDay, winners, [.. winners.Select(w => w.Token)], random);

                Assert.That(drawn.Where(w => !passed[w.EpisodeId].Contains(w.Token)), Is.Empty, $"seed {seed}");
                winners.AddRange(drawn);
            }

            Assert.That(winners.Select(w => w.Token), Is.Unique, $"seed {seed}");
            Assert.That(winners.Select(w => (w.EpisodeId, w.Place)), Is.Unique, $"seed {seed}");
            Assert.That(winners.Where(w => w.Place > perDay), Is.Empty, $"seed {seed}");
            var overall = CompetitionMega.Overall(Episodes(passed, episodes), minimum, [.. winners.Select(w => w.Token)]);
            Assert.That(overall.Intersect(winners.Select(w => w.Token)), Is.Empty, $"seed {seed}");
            Assert.That(overall.Where(token => passed.Count(p => p.Contains(token)) < minimum), Is.Empty, $"seed {seed}");
        }
    }

    [Test]
    public void A_draw_fills_only_the_empty_places()
    {
        var drawn = CompetitionMega.Daily([new(7, 1, [1, 2, 3])], 2, [new(7, 1, 1)], [1], new Seeded(1));

        Assert.That(drawn.Select(w => (w.EpisodeId, w.Place)), Is.EqualTo((List<(int, int)>)[(7, 2)]));
        Assert.That(drawn[0].Token, Is.AnyOf(2, 3));
    }

    private static EpisodePassers[] Episodes(HashSet<int>[] passed, int count) =>
        [.. Enumerable.Range(0, count).Select(i => new EpisodePassers(i, i + 1, [.. passed[i].Order()]))];
}
