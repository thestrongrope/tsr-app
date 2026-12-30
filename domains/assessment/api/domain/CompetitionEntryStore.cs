using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>A member's entry of one episode: the option chosen for each question id, and the score.</summary>
internal sealed record StoredEntry(Dictionary<int, int> Answers, int Correct, int Questions);

/// <summary>The score of one member's entry of one episode.</summary>
internal sealed record EntryScore(int Token, int Correct, int Questions, int EpisodeId);

/// <summary>A winner that stands (not replaced). A Mega quiz's overall winners have no episode: prize 1 is the Mega winner, prize 2 the TSR student.</summary>
internal sealed record StoredWinner(int Prize, int Place, int Token, string Name, string City, int? EpisodeId, string PrizeLabel, bool Published = false, int Id = 0);

/// <summary>A member as their profile has them.</summary>
internal sealed record Profile(string Name, string City, string Country);

/// <summary>A member a quiz admin added to the left-out list (true) or took off it (false).</summary>
internal sealed record HandChoice(int Token, bool LeftOut);

/// <summary>
/// The tables of who takes part (assessment.competition_entries, competition_winners, competition_left_out) and the members' profiles (membership.v_members). The caller locks the quiz row.
/// </summary>
internal static class CompetitionEntryStore
{
    private const int MaxEntries = 1_000_000;
    // Above what the settings allow: 30 episodes of 1,000 daily winners and the 2 overall ones.
    private const int MaxWinnerRows = 40_000;

    public static async Task<StoredEntry?> FindAsync(DbTx tx, int episodeId, int token, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select answers::text as "Answers", correct as "Correct", questions as "Questions"
            from assessment.competition_entries where episode_id = {episodeId} and token = {token}
            """,
            row => new StoredEntry(JsonSerializer.Deserialize(row.Text("Answers"), AssessmentJson.Default.EntryAnswers)!, row.Int("Correct"), row.Int("Questions")),
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>The member's entries of the whole quiz, by episode id.</summary>
    public static async Task<Dictionary<int, StoredEntry>> OfMemberAsync(DbTx tx, int competitionId, int token, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select e.episode_id as "EpisodeId", e.answers::text as "Answers", e.correct as "Correct", e.questions as "Questions"
            from assessment.competition_entries e join assessment.competition_episodes p on p.id = e.episode_id
            where p.competition_id = {competitionId} and e.token = {token} limit {MaxEntries}
            """,
            row => (EpisodeId: row.Int("EpisodeId"), Entry: new StoredEntry(JsonSerializer.Deserialize(row.Text("Answers"), AssessmentJson.Default.EntryAnswers)!, row.Int("Correct"), row.Int("Questions"))),
            ct);
        return rows.ToDictionary(r => r.EpisodeId, r => r.Entry);
    }

    /// <summary>False when the member already has an entry of this episode: the first one stays.</summary>
    public static async Task<bool> InsertAsync(DbTx tx, int episodeId, int token, StoredEntry entry, DateTimeOffset at, CancellationToken ct)
    {
        var answers = JsonSerializer.Serialize(entry.Answers, AssessmentJson.Default.EntryAnswers);
        return await tx.ExecuteAsync(
            $"""
            insert into assessment.competition_entries (episode_id, token, answers, correct, questions, entered_at)
            values ({episodeId}, {token}, {answers}::jsonb, {entry.Correct}, {entry.Questions}, {at})
            on conflict (episode_id, token) do nothing
            """,
            ct) == 1;
    }

    public static async Task<int> CountAsync(DbTx tx, int episodeId, CancellationToken ct) =>
        (await tx.ScalarAsync<int>($"select count(*)::int from assessment.competition_entries where episode_id = {episodeId}", ct))!.Value;

    public static async Task<bool> AnyAsync(DbTx tx, int competitionId, CancellationToken ct) =>
        (await ScoresAsync(tx, competitionId, 1, ct)).Count > 0;

    public static Task<List<EntryScore>> ScoresAsync(DbTx tx, int competitionId, CancellationToken ct) => ScoresAsync(tx, competitionId, MaxEntries, ct);

    /// <summary>Scores every entry of the episode again by the questions it has now.</summary>
    public static Task<int> RescoreAsync(DbTx tx, int episodeId, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"""
            update assessment.competition_entries e set
                correct = (select count(*)::int from assessment.competition_questions q where q.episode_id = e.episode_id and e.answers ->> q.id::text = q.correct_option::text),
                questions = (select count(*)::int from assessment.competition_questions q where q.episode_id = e.episode_id)
            where e.episode_id = {episodeId}
            """,
            ct);

    public static Task<List<StoredWinner>> WinnersAsync(DbTx tx, int competitionId, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select prize as "Prize", place as "Place", token as "Token", name::text as "Name", city::text as "City", episode_id as "EpisodeId", prize_label::text as "PrizeLabel", published_at is not null as "Published", id as "Id"
            from assessment.competition_winners where competition_id = {competitionId} and replaced_at is null order by prize, place limit {MaxWinnerRows}
            """,
            row => new StoredWinner(row.Int("Prize"), row.Int("Place"), row.Int("Token"), row.Text("Name"), row.Text("City"), row.IntOrNull("EpisodeId"), row.Text("PrizeLabel"), row.Bool("Published"), row.Int("Id")),
            ct);

    public static async Task InsertWinnerAsync(DbTx tx, int competitionId, StoredWinner winner, int by, DateTimeOffset at, CancellationToken ct) =>
        await tx.ExecuteAsync(
            $"""
            insert into assessment.competition_winners (competition_id, episode_id, prize, prize_label, place, token, name, city, drawn_at, drawn_by)
            values ({competitionId}, {winner.EpisodeId}, {winner.Prize}, {winner.PrizeLabel}, {winner.Place}, {winner.Token}, {winner.Name}, {winner.City}, {at}, {by})
            """,
            ct);

    /// <summary>Puts the episode's winners away, with when and by whom.</summary>
    public static Task<int> ReplaceWinnersAsync(DbTx tx, int episodeId, int by, DateTimeOffset at, CancellationToken ct) =>
        tx.ExecuteAsync($"update assessment.competition_winners set replaced_at = {at}, replaced_by = {by} where episode_id = {episodeId} and replaced_at is null", ct);

    /// <summary>Publishes every winner of the quiz that stands and is not yet published; answers how many.</summary>
    public static Task<int> PublishWinnersAsync(DbTx tx, int competitionId, DateTimeOffset at, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"update assessment.competition_winners set published_at = {at} where competition_id = {competitionId} and replaced_at is null and published_at is null", ct);

    /// <summary>Whether the quiz's page has anyone on it (domain/CompetitionWinnersPage.cs).</summary>
    public static async Task<bool> AnyPublishedAsync(DbTx tx, int competitionId, CancellationToken ct) =>
        (await tx.ScalarAsync<bool>(
            $"select exists (select 1 from assessment.competition_winners where competition_id = {competitionId} and replaced_at is null and published_at is not null and name <> '')",
            ct))!.Value;

    public static async Task ClearAsync(DbTx tx, int competitionId, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"delete from assessment.competition_entries where episode_id in (select id from assessment.competition_episodes where competition_id = {competitionId})", ct);
        await tx.ExecuteAsync($"delete from assessment.competition_winners where competition_id = {competitionId}", ct);
    }

    public static Task<List<HandChoice>> HandChoicesAsync(DbTx tx, int competitionId, CancellationToken ct) =>
        tx.ListAsync(
            $"""select token as "Token", left_out as "LeftOut" from assessment.competition_left_out where competition_id = {competitionId} order by token limit {MaxEntries}""",
            row => new HandChoice(row.Int("Token"), row.Bool("LeftOut")),
            ct);

    public static async Task SetHandChoiceAsync(DbTx tx, int competitionId, HandChoice choice, int by, DateTimeOffset at, CancellationToken ct) =>
        await tx.ExecuteAsync(
            $"""
            insert into assessment.competition_left_out (competition_id, token, left_out, changed_at, changed_by)
            values ({competitionId}, {choice.Token}, {choice.LeftOut}, {at}, {by})
            on conflict (competition_id, token) do update set left_out = excluded.left_out, changed_at = excluded.changed_at, changed_by = excluded.changed_by
            """,
            ct);

    /// <summary>The profiles of the members among <paramref name="tokens"/> that are still members.</summary>
    public static async Task<Dictionary<int, Profile>> ProfilesAsync(DbTx tx, IReadOnlyCollection<int> tokens, CancellationToken ct)
    {
        var wanted = tokens.Distinct().ToArray();
        var rows = await tx.ListAsync(
            $"""select token as "Token", name as "Name", city as "City", country as "Country" from membership.v_members where token = any({wanted}) and token <> 0""",
            row => (Token: row.Int("Token"), Profile: new Profile(row.TextOrNull("Name") ?? string.Empty, row.TextOrNull("City") ?? string.Empty, row.TextOrNull("Country") ?? string.Empty)),
            ct);
        return rows.GroupBy(r => r.Token).ToDictionary(g => g.Key, g => g.First().Profile);
    }

    public static Task EnteredEventAsync(DbTx tx, CompetitionEntered entered, TimeProvider clock, CancellationToken ct) =>
        Outbox.WriteAsync(tx, "assessment.competition_entered", entered, AssessmentJson.Default.CompetitionEntered, clock, ct);

    private static Task<List<EntryScore>> ScoresAsync(DbTx tx, int competitionId, int limit, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select e.token as "Token", e.correct as "Correct", e.questions as "Questions", e.episode_id as "EpisodeId"
            from assessment.competition_entries e join assessment.competition_episodes p on p.id = e.episode_id
            where p.competition_id = {competitionId} order by e.id limit {limit}
            """,
            row => new EntryScore(row.Int("Token"), row.Int("Correct"), row.Int("Questions"), row.Int("EpisodeId")),
            ct);
}
