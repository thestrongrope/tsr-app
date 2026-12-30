using System.Globalization;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The part of the run report only a Mega quiz has: its episodes with their daily winners, the overall winners and whether enough different members passed (pure).</summary>
internal static class CompetitionMegaReport
{
    public static RunBody Fill(RunBody report, StoredCompetition quiz, CompetitionField field, TimeProvider clock, bool drawing)
    {
        var percent = quiz.Settings.PassingPercent;
        var passed = field.Scores.Where(s => CompetitionPlay.Passes(s.Correct, s.Questions, percent)).Select(s => (s.EpisodeId, s.Token)).ToHashSet();
        var minimum = Minimum(quiz);
        var daily = field.Winners.Where(w => w.EpisodeId is not null).ToList();
        var episodes = quiz.Episodes.Select(episode => new RunEpisode(
            episode.Number,
            CompetitionBody.InIndia(episode.StartsAt),
            episode.QuestionCount,
            field.Scores.Count(s => s.EpisodeId == episode.Id),
            passed.Count(p => p.EpisodeId == episode.Id),
            [.. daily.Where(w => w.EpisodeId == episode.Id).Select(w => Winner(w, passed.Contains((episode.Id!.Value, w.Token))))])).ToList();
        var started = Started(quiz, clock).Select(e => e.Number).ToHashSet();
        var empty = episodes
            .Where(e => started.Contains(e.Number))
            .Select(e => (e.Number, Places: Winners(quiz) - e.Winners.Count))
            .Where(e => e.Places > 0)
            .ToList();
        var overall = field.Winners.Where(w => w.EpisodeId is null)
            .ToDictionary(w => w.Prize, w => Winner(w, passed.Count(p => p.Token == w.Token) >= minimum));
        return report with
        {
            DrawOffered = started.Count > 0,
            Undrawn = empty.Sum(e => e.Places),
            NoLongerPass = episodes.SelectMany(e => e.Winners).Concat(overall.Values).Count(w => !w.Passes),
            Message = drawing && empty.Count > 0 ? Undrawn(empty) : null,
            Episodes = episodes,
            Mega = overall.GetValueOrDefault(CompetitionMega.MegaPrize),
            MegaStudent = overall.GetValueOrDefault(CompetitionMega.StudentPrize),
            Shortage = Shortage(quiz, field, clock),
            AgainEpisode = episodes.LastOrDefault(e => e.Winners.Count > 0)?.Number,
            OverallOffered = episodes.All(e => e.Winners.Count > 0),
        };
    }

    /// <summary>The episodes that have started, each with those who passed it and can win.</summary>
    public static List<EpisodePassers> Passers(StoredCompetition quiz, CompetitionField field, TimeProvider clock)
    {
        var canWin = field.Entrants.Where(CompetitionDraw.CanWin).Select(e => e.Token).ToHashSet();
        var percent = quiz.Settings.PassingPercent;
        return
        [
            .. Started(quiz, clock).Select(episode => new EpisodePassers(
                episode.Id!.Value,
                episode.Number,
                [.. field.Scores.Where(s => s.EpisodeId == episode.Id && CompetitionPlay.Passes(s.Correct, s.Questions, percent) && canWin.Contains(s.Token)).Select(s => s.Token)])),
        ];
    }

    /// <summary>How many episodes a member must pass for the overall prizes: all of them when none is set.</summary>
    public static int Minimum(StoredCompetition quiz) => quiz.Settings.MinimumEpisodes ?? quiz.Episodes.Count;

    public static int Winners(StoredCompetition quiz) => quiz.Settings.Prizes.Count > 0 ? quiz.Settings.Prizes[0].Winners ?? 0 : 0;

    private static IEnumerable<CompetitionEpisode> Started(StoredCompetition quiz, TimeProvider clock) => quiz.Episodes.Where(e => e.StartsAt <= clock.GetUtcNow());

    private static RunWinner Winner(StoredWinner winner, bool passes) => new(winner.Place, winner.Token, winner.Name, winner.City, passes);

    private static string Undrawn(IReadOnlyList<(int Number, int Places)> empty) =>
        "Undrawn: " + string.Join(", ", empty.Select(e => string.Create(CultureInfo.InvariantCulture, $"episode {e.Number} ({e.Places} {(e.Places == 1 ? "winner" : "winners")})")))
        + ". Nobody else who passed can win, and nobody wins two daily prizes.";

    /// <summary>The started episodes with entries that cannot all get their winners from different members, or null.</summary>
    private static string? Shortage(StoredCompetition quiz, CompetitionField field, TimeProvider clock)
    {
        var holders = field.Winners.Select(w => w.Token).ToHashSet();
        var entered = field.Scores.Select(s => s.EpisodeId).ToHashSet();
        var needs = Passers(quiz, field, clock)
            .Where(e => entered.Contains(e.EpisodeId))
            .Select(e => (e.Number, Candidates: (IReadOnlyList<int>)[.. e.Passed.Where(t => !holders.Contains(t))], Needed: Winners(quiz) - field.Winners.Count(w => w.EpisodeId == e.EpisodeId)))
            .Where(e => e.Needed > 0)
            .ToDictionary(e => e.Number, e => (e.Candidates, e.Needed));
        if (DistinctWinners.Short(needs) is not { } lacking)
        {
            return null;
        }

        var needed = lacking.Sum(n => needs[n].Needed);
        var members = lacking.SelectMany(n => needs[n].Candidates).Distinct().Count();
        var episodes = lacking.Count == 1
            ? string.Create(CultureInfo.InvariantCulture, $"episode {lacking[0]} needs")
            : "episodes " + string.Join(", ", lacking.SkipLast(1)) + string.Create(CultureInfo.InvariantCulture, $" and {lacking[^1]} together need");
        var can = members == 0 ? "no member can win" : string.Create(CultureInfo.InvariantCulture, $"only {members} {(members == 1 ? "member" : "members")} can win");
        var it = needed == 1 ? "it" : "them";
        return string.Create(CultureInfo.InvariantCulture, $"Not enough different members: {episodes} {needed} {(needed == 1 ? "winner" : "winners")}, but {can} {it}.");
    }
}
