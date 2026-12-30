namespace Tsr.Assessment.Api.Domain;

/// <summary>An episode of a Mega quiz with those who passed it and can win.</summary>
internal sealed record EpisodePassers(int EpisodeId, int Number, IReadOnlyList<int> Passed);

/// <summary>A daily winner's place within an episode (from 1).</summary>
internal sealed record EpisodeWinner(int EpisodeId, int Place, int Token);

/// <summary>Who can be drawn in a Mega quiz of our own (pure; the draw itself is <see cref="CompetitionDraw"/>).</summary>
internal static class CompetitionMega
{
    /// <summary>The prize numbers of the two overall winners, which have no episode.</summary>
    public const int MegaPrize = 1;

    public const int StudentPrize = 2;

    /// <summary>
    /// A winner for each empty place of each episode, in order, among those who passed it: <paramref name="standing"/> are the winners already in their places, <paramref name="holders"/> everyone who holds a prize of this quiz, of any kind.
    /// Nobody is drawn twice.
    /// </summary>
    public static List<EpisodeWinner> Daily(
        IReadOnlyList<EpisodePassers> episodes, int winners, IReadOnlyCollection<EpisodeWinner> standing, IReadOnlyCollection<int> holders, IQuizRandom random)
    {
        var held = holders.ToHashSet();
        var drawn = new List<EpisodeWinner>();
        foreach (var episode in episodes.OrderBy(e => e.Number))
        {
            var placed = standing.Where(w => w.EpisodeId == episode.EpisodeId).Select(w => new Place(1, w.Place, w.Token)).ToList();
            var places = CompetitionDraw.Draw([winners], placed, [.. episode.Passed.Where(token => !held.Contains(token))], random);
            foreach (var place in places)
            {
                held.Add(place.Token);
                drawn.Add(new EpisodeWinner(episode.EpisodeId, place.Number, place.Token));
            }
        }

        return drawn;
    }

    /// <summary>Who can win an overall prize: passed at least <paramref name="minimum"/> episodes, on any days, and holds no daily prize.</summary>
    public static List<int> Overall(IReadOnlyList<EpisodePassers> episodes, int minimum, IReadOnlyCollection<int> dailyWinners) =>
        [.. episodes.SelectMany(e => e.Passed).GroupBy(token => token).Where(g => g.Count() >= minimum && !dailyWinners.Contains(g.Key)).Select(g => g.Key).Order()];
}
