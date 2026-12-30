namespace Tsr.Assessment.Api.Domain;

/// <summary>A member who entered, with what decides whether they can win; <c>Member</c> is one whose profile has a name and a country.</summary>
internal sealed record Entrant(int Token, bool Passed, bool Member, bool ExcludedCountry, bool LeftOut);

/// <summary>One winner's place: the prize (from 1) and the place within it (from 1).</summary>
internal sealed record Place(int Prize, int Number, int Token);

/// <summary>An episode held, of any quiz, with its winners.</summary>
internal sealed record HeldEpisode(DateTimeOffset At, IReadOnlyList<int> Winners);

/// <summary>The winners draw of a quiz of our own (pure; the one source of chance is <see cref="IQuizRandom"/>).</summary>
internal static class CompetitionDraw
{
    public static List<int> Candidates(IReadOnlyList<Entrant> entrants) => [.. entrants.Where(e => e.Passed && CanWin(e)).Select(e => e.Token)];

    /// <summary>Whether this person may be drawn once they have passed.</summary>
    public static bool CanWin(Entrant entrant) => entrant is { Member: true, ExcludedCountry: false, LeftOut: false };

    /// <summary>A winner for each place of <paramref name="counts"/> (winners of each prize) that has none in <paramref name="standing"/>, as far as the candidates reach; nobody twice.</summary>
    public static List<Place> Draw(IReadOnlyList<int> counts, IReadOnlyCollection<Place> standing, IReadOnlyList<int> candidates, IQuizRandom random)
    {
        var winning = standing.Select(p => p.Token).ToHashSet();
        var taken = standing.Select(p => (p.Prize, p.Number)).ToHashSet();
        var drawn = new List<Place>();
        var empty = counts.SelectMany((count, prize) => Enumerable.Range(1, count).Select(number => (Prize: prize + 1, Number: number))).Where(p => !taken.Contains(p));
        foreach (var (prize, number) in empty)
        {
            if (QuizDraw.CalcWinner(candidates, winning, random) is not { } token)
            {
                break;
            }

            winning.Add(token);
            drawn.Add(new Place(prize, number, token));
        }

        return drawn;
    }
}

/// <summary>So that prizes reach more people: the winners of the last episodes held before a quiz (pure).</summary>
internal static class RecentWinners
{
    public static HashSet<int> Of(IReadOnlyList<HeldEpisode> held, DateTimeOffset before, int episodes) =>
        [.. held.Where(e => e.At < before).OrderByDescending(e => e.At).Take(episodes).SelectMany(e => e.Winners)];
}
