using System.Diagnostics;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

[TestFixture]
public sealed class DistinctWinnersTests
{
    private const int Cases = 3000;

    [Test]
    public void The_verdict_is_that_of_a_brute_force_check_over_many_small_cases()
    {
        var random = new Random(199);
        for (var number = 0; number < Cases; number++)
        {
            var byDay = Enumerable.Range(1, random.Next(1, 5)).ToDictionary(
                day => day,
                _ => ((IReadOnlyList<int>)[.. Enumerable.Range(1, 7).Where(_ => random.Next(2) == 0).OrderBy(_ => random.Next())], Needed: random.Next(0, 4)));

            var lacking = DistinctWinners.Short(byDay);

            Assert.That(lacking is null, Is.EqualTo(Fits(byDay, [.. byDay.Keys], 0, [])), $"case {number}");
            if (lacking is not null)
            {
                Assert.That(lacking.SelectMany(d => byDay[d].Item1).Distinct().Count(), Is.LessThan(lacking.Sum(d => byDay[d].Needed)), $"case {number}");
            }
        }
    }

    [Test]
    public void Many_winners_from_the_same_candidates_are_judged_quickly()
    {
        IReadOnlyList<int> everyone = [.. Enumerable.Range(1, 2000)];
        var byDay = Enumerable.Range(1, 5).ToDictionary(day => day, _ => (everyone, 500));
        var watch = Stopwatch.StartNew();

        var lacking = DistinctWinners.Short(byDay);

        Assert.That(lacking, Is.EqualTo((int[])[1, 2, 3, 4, 5]));
        Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(3)));
    }

    /// <summary>Tries every way to give the places of the episodes, one place at a time, to candidates not yet used.</summary>
    private static bool Fits(Dictionary<int, (IReadOnlyList<int> Candidates, int Needed)> byDay, int[] days, int place, HashSet<int> used)
    {
        var places = days.SelectMany(d => Enumerable.Repeat(d, byDay[d].Needed)).ToArray();
        if (place == places.Length)
        {
            return true;
        }

        foreach (var token in byDay[places[place]].Candidates)
        {
            if (!used.Add(token))
            {
                continue;
            }

            var fits = Fits(byDay, days, place + 1, used);
            used.Remove(token);
            if (fits)
            {
                return true;
            }
        }

        return false;
    }
}
