namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// What a quiz still lacks before it could go live (pure). A Grand quiz needs its registration day, start, end, a question and a prize with its winners; a Mega quiz needs the same of its first episode, and a start for every episode.
/// A correct option is never lacking: a question is only saved with one.
/// </summary>
internal static class CompetitionReadiness
{
    public static IReadOnlyList<string> Missing(Competition competition, IReadOnlyList<CompetitionEpisode> episodes)
    {
        var mega = competition.Kind == Competition.Mega;
        var missing = new List<string>();
        if (competition.RegistrationAt is null)
        {
            missing.Add("Set the day registration opens.");
        }

        missing.AddRange(episodes.Where(e => e.StartsAt is null).Select(e => mega ? $"Set when episode {e.Number} starts." : "Set when the quiz starts."));
        if (competition.EndsAt is null)
        {
            missing.Add(mega ? "Set when the winner announcement episode starts." : "Set when the quiz ends.");
        }

        if (episodes.Any(e => e.Number == 1 && e.QuestionCount == 0))
        {
            missing.Add(mega ? "Add at least one question to episode 1." : "Add at least one question.");
        }

        if (mega)
        {
            if (competition.Prizes.Count == 0 || competition.Prizes[0].Winners is null)
            {
                missing.Add("Set the number of daily winners.");
            }

            return missing;
        }

        if (competition.Prizes.Count == 0)
        {
            missing.Add("Add at least one prize.");
        }

        missing.AddRange(competition.Prizes.Where(p => p.Winners is null).Select(p => $"Set the number of winners for the prize {p.Label}."));
        return missing;
    }
}
