namespace Tsr.Assessment.Api.Domain;

/// <summary>A winner as anyone sees them: never a member number.</summary>
internal sealed record PublicWinner(string Name, string City);

internal sealed record PublicEpisode(int Number, IReadOnlyList<PublicWinner> Winners);

internal sealed record PublicPrize(string Label, IReadOnlyList<PublicWinner> Winners);

/// <summary>A quiz's public winners page. A Grand quiz's winners are under <c>prizes</c>; a Mega quiz's daily ones under <c>episodes</c>, latest first, its overall ones under <c>mega_winner</c> and <c>student_winner</c>.</summary>
internal sealed record WinnersBody(
    string Title,
    string Series,
    string Kind,
    string? BannerUrl,
    PublicWinner? MegaWinner,
    PublicWinner? StudentWinner,
    IReadOnlyList<PublicEpisode> Episodes,
    IReadOnlyList<PublicPrize> Prizes);

/// <summary>What the public page shows (pure): the published winners that stand, without those whose name was erased with their account.</summary>
internal static class CompetitionWinnersPage
{
    public static WinnersBody Build(StoredCompetition quiz, IReadOnlyList<StoredWinner> standing)
    {
        var shown = standing.Where(w => w.Published && w.Name.Length > 0).ToList();
        var mega = quiz.Settings.Kind == Competition.Mega;
        return new WinnersBody(
            quiz.Settings.Title,
            quiz.Settings.Series,
            quiz.Settings.Kind,
            quiz.BannerUrl,
            Overall(shown, mega, CompetitionMega.MegaPrize),
            Overall(shown, mega, CompetitionMega.StudentPrize),
            mega
                ? [.. quiz.Episodes.OrderByDescending(e => e.Number)
                    .Select(e => new PublicEpisode(e.Number, Public(shown.Where(w => w.EpisodeId == e.Id))))
                    .Where(e => e.Winners.Count > 0)]
                : [],
            mega
                ? []
                : [.. shown.GroupBy(w => (w.Prize, Label: LabelOf(quiz, w))).OrderBy(g => g.Key.Prize).Select(g => new PublicPrize(g.Key.Label, Public(g)))]);
    }

    /// <summary>The prize a Grand quiz's winner was drawn for; one stored without its name takes the quiz's own.</summary>
    public static string LabelOf(StoredCompetition quiz, StoredWinner winner) =>
        winner.PrizeLabel.Length > 0 ? winner.PrizeLabel : quiz.Settings.Prizes.ElementAtOrDefault(winner.Prize - 1)?.Label ?? string.Empty;

    private static PublicWinner? Overall(List<StoredWinner> shown, bool mega, int prize) =>
        mega ? Public(shown.Where(w => w.EpisodeId is null && w.Prize == prize)).FirstOrDefault() : null;

    private static List<PublicWinner> Public(IEnumerable<StoredWinner> winners) => [.. winners.Select(w => new PublicWinner(w.Name, w.City))];
}
