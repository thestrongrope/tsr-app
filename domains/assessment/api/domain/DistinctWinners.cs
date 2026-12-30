namespace Tsr.Assessment.Api.Domain;

/// <summary>Can every episode get its winners when nobody wins twice (pure)? Shared by the draw of a Google Mega quiz and of one of our own.</summary>
internal static class DistinctWinners
{
    /// <summary>Largest number of episodes for which the failing subset is named by PHP's own subset search (2^12 subsets); above it the set is the one the matching found.</summary>
    private const int NamedBySubsetSearch = 12;

    /// <summary>
    /// Null when every episode can get its <c>Needed</c> winners from distinct candidates, else the episodes that together lack them. Decided by a matching (a candidate serves one episode), which gives the
    /// verdict of PHP's Hall check without trying 2^n subsets. Only a failure is named: with up to <see cref="NamedBySubsetSearch"/> episodes by PHP's own search (its first failing subset in mask order), above that by the
    /// episodes the matching could not serve.
    /// </summary>
    public static List<int>? Short(IReadOnlyDictionary<int, (IReadOnlyList<int> Candidates, int Needed)> byDay)
    {
        var started = byDay.Keys.Order().ToList();
        var violators = HallViolators(started, byDay);
        if (violators is null)
        {
            return null;
        }

        return started.Count <= NamedBySubsetSearch ? FirstFailingSubset(started, byDay) ?? violators : violators;
    }

    /// <summary>PHP's loop: the first subset (in mask order) whose candidates do not cover its demand.</summary>
    private static List<int>? FirstFailingSubset(List<int> started, IReadOnlyDictionary<int, (IReadOnlyList<int> Candidates, int Needed)> byDay)
    {
        for (var mask = 1; mask < 1 << started.Count; mask++)
        {
            var subset = started.Where((_, i) => (mask & (1 << i)) != 0).ToList();
            var union = subset.SelectMany(d => byDay[d].Candidates).ToHashSet();
            if (union.Count < subset.Sum(d => (long)byDay[d].Needed))
            {
                return subset;
            }
        }

        return null;
    }

    /// <summary>Null when every started episode can get its winners from distinct candidates; else episodes that together need more than their candidates can give (a Hall violator).</summary>
    private static List<int>? HallViolators(List<int> started, IReadOnlyDictionary<int, (IReadOnlyList<int> Candidates, int Needed)> byDay)
    {
        var owner = new Dictionary<int, int>();
        foreach (var day in started)
        {
            var need = Math.Max(0, byDay[day].Needed);
            if (need > byDay[day].Candidates.Count)
            {
                return [day];
            }

            for (var unit = 0; unit < need; unit++)
            {
                var visitedDays = new HashSet<int>();
                if (!Assign(day, byDay, owner, new HashSet<int>(), visitedDays))
                {
                    return [.. visitedDays.Order()];
                }
            }
        }

        return null;
    }

    /// <summary>One augmenting path: give <paramref name="day"/> one more candidate, moving other episodes to their other candidates where needed. An episode is entered once in a search, so depth is at most the number of episodes.</summary>
    private static bool Assign(int day, IReadOnlyDictionary<int, (IReadOnlyList<int> Candidates, int Needed)> byDay, Dictionary<int, int> owner, HashSet<int> visitedTokens, HashSet<int> visitedDays)
    {
        // The frame that entered the episode first goes on with its other candidates.
        if (!visitedDays.Add(day))
        {
            return false;
        }

        foreach (var token in byDay[day].Candidates)
        {
            if (!visitedTokens.Add(token))
            {
                continue;
            }

            if (!owner.TryGetValue(token, out var holder) || Assign(holder, byDay, owner, visitedTokens, visitedDays))
            {
                owner[token] = day;
                return true;
            }
        }

        return false;
    }
}
