using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>An episode of a live quiz that has a start and no question.</summary>
internal sealed record UnreadyEpisode(int CompetitionId, int EpisodeId, int Number, DateTimeOffset StartsAt, string Kind, string Title);

/// <summary>
/// The warning that an episode has no questions: shown to a quiz admin on the run screen and the list row at any time, and sent once the day before it starts (workers/QuizReminderWorker.cs).
/// Only for a live quiz that has not ended.
/// </summary>
internal static class CompetitionWarnings
{
    private const int MaxEpisodes = 1000;

    public static string Sentence(int number, DateTimeOffset startsAt, DateTimeOffset now) =>
        string.Create(CultureInfo.InvariantCulture, $"Episode {number} has no questions. It {(startsAt <= now ? "started" : "starts")} on {CompetitionRules.When(startsAt)} (India time).");

    /// <summary>The sentences of each quiz among <paramref name="competitionIds"/> that has any, in episode order.</summary>
    public static async Task<Dictionary<int, List<string>>> OfAsync(DbTx tx, IReadOnlyList<int> competitionIds, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        int[] ids = [.. competitionIds];
        var episodes = await tx.ListAsync(
            $"""
            select c.id as "CompetitionId", p.id as "EpisodeId", p.number as "Number", p.starts_at as "StartsAt", c.kind::text as "Kind", c.title::text as "Title"
            from assessment.competition_episodes p join assessment.competitions c on c.id = p.competition_id
            where c.id = any({ids}) and c.state = 'live' and c.ends_at > {now} and p.starts_at is not null
              and not exists (select 1 from assessment.competition_questions q where q.episode_id = p.id)
            order by c.id, p.number limit {MaxEpisodes}
            """,
            Read,
            ct);
        return episodes.GroupBy(e => e.CompetitionId).ToDictionary(g => g.Key, g => g.Select(e => Sentence(e.Number, e.StartsAt, now)).ToList());
    }

    /// <summary>
    /// The episodes that start within <paramref name="ahead"/> without a question and were not warned about for that start, each marked as warned: the caller sends the warning in the same transaction.
    /// </summary>
    public static Task<List<UnreadyEpisode>> ClaimAsync(DbTx tx, TimeSpan ahead, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var until = now + ahead;
        return tx.ListAsync(
            $"""
            update assessment.competition_episodes p set warned_for = p.starts_at
            from assessment.competitions c
            where c.id = p.competition_id and c.state = 'live' and c.ends_at > {now} and p.starts_at > {now} and p.starts_at <= {until}
              and p.warned_for is distinct from p.starts_at
              and not exists (select 1 from assessment.competition_questions q where q.episode_id = p.id)
            returning c.id as "CompetitionId", p.id as "EpisodeId", p.number as "Number", p.starts_at as "StartsAt", c.kind::text as "Kind", c.title::text as "Title"
            """,
            Read,
            ct);
    }

    private static UnreadyEpisode Read(DbRow row) =>
        new(row.Int("CompetitionId"), row.Int("EpisodeId"), row.Int("Number"), row.Instant("StartsAt"), row.Text("Kind"), row.Text("Title"));
}
