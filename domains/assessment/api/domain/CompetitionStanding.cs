using System.Globalization;
using System.Text.Json.Nodes;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Who asks for a quiz: the member's number (null signed out) and whether they hold quiz:admin.</summary>
internal readonly record struct Viewer(int? Token, bool QuizAdmin);

/// <summary>
/// Who sees a quiz of our own and who can win it, read by the member routes, GET /quiz/info, the run report and the draw. A quiz that is live is seen by every member; one in testing by quiz admins and the members invited to it, its title marked as a test.
/// Left out of the draw: winners of the recent episodes held before the quiz starts (our live quizzes and the Google quiz as quiz_state holds it; a quiz in testing is never a source), changed by hand by a quiz admin,
/// whose choice wins. Worked out when asked, never stored.
/// </summary>
internal static class CompetitionStanding
{
    public const string RecentWinner = "recent_winner";
    public const string ByHand = "by_hand";

    private const int MaxTokensPerEpisode = 10_000;

    private const string TestMark = "TEST, prizes are not real: ";

    /// <summary>The quiz as this caller may see it, or null: the same answer as for one that does not exist.</summary>
    public static async Task<StoredCompetition?> VisibleAsync(DbTx tx, int id, Viewer viewer, CancellationToken ct)
    {
        var stored = await CompetitionStore.FindAsync(tx, id, ct);
        if (stored is null || stored.State == Competition.Live)
        {
            return stored;
        }

        var sees = viewer.QuizAdmin || (viewer.Token is { } token && await CompetitionInvitedStore.IsInvitedAsync(tx, id, token, ct));
        return sees ? Marked(stored) : null;
    }

    /// <summary>The quiz as a member reads it: a quiz in testing says so in its title. The stored title stays, and the admin pages show that one.</summary>
    public static StoredCompetition Marked(StoredCompetition quiz) =>
        quiz.State == Competition.Testing ? quiz with { Settings = quiz.Settings with { Title = TestMark + quiz.Settings.Title } } : quiz;

    public static async Task<bool> IsQuizAdminAsync(Permissions permissions, Caller? caller, CancellationToken ct) =>
        caller is not null && await permissions.CanAsync(caller, "quiz:admin", AccessTarget.None, ct);

    /// <summary>The members left out of the draw, each with why (<see cref="RecentWinner"/> or <see cref="ByHand"/>).</summary>
    public static async Task<Dictionary<int, string>> LeftOutAsync(DbTx tx, StoredCompetition quiz, TimeProvider clock, CancellationToken ct)
    {
        var before = quiz.Episodes.Count > 0 ? quiz.Episodes[0].StartsAt ?? clock.GetUtcNow() : clock.GetUtcNow();
        var held = new List<HeldEpisode>();
        held.AddRange(await OursAsync(tx, quiz.Id, before, quiz.Settings.RecentWinnerEpisodes, ct));
        held.AddRange(await OurAnnouncementsAsync(tx, quiz.Id, before, quiz.Settings.RecentWinnerEpisodes, ct));
        held.AddRange(await GoogleAsync(tx, ct));
        var recent = RecentWinners.Of(held, before, quiz.Settings.RecentWinnerEpisodes);
        var resolved = await LinkedTokens.ResolveAsync(tx, recent, ct);
        var leftOut = resolved.Values.Distinct().ToDictionary(token => token, _ => RecentWinner);
        foreach (var choice in await CompetitionEntryStore.HandChoicesAsync(tx, quiz.Id, ct))
        {
            if (choice.LeftOut)
            {
                leftOut[choice.Token] = ByHand;
            }
            else
            {
                leftOut.Remove(choice.Token);
            }
        }

        return leftOut;
    }

    private static Task<List<HeldEpisode>> OursAsync(DbTx tx, int competitionId, DateTimeOffset before, int episodes, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select p.starts_at as "At",
                   array(select w.token from assessment.competition_winners w where w.episode_id = p.id and w.replaced_at is null limit {MaxTokensPerEpisode}) as "Winners"
            from assessment.competition_episodes p join assessment.competitions c on c.id = p.competition_id
            where c.state = 'live' and c.id <> {competitionId} and p.starts_at < {before}
            order by p.starts_at desc limit {episodes}
            """,
            row => new HeldEpisode(row.Instant("At"), row.IntArray("Winners")),
            ct);

    /// <summary>A Mega quiz's winner announcement counts as one more episode, at its end, with the overall winners.</summary>
    private static Task<List<HeldEpisode>> OurAnnouncementsAsync(DbTx tx, int competitionId, DateTimeOffset before, int quizzes, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select c.ends_at as "At",
                   array(select w.token from assessment.competition_winners w where w.competition_id = c.id and w.episode_id is null and w.replaced_at is null limit {MaxTokensPerEpisode}) as "Winners"
            from assessment.competitions c
            where c.state = 'live' and c.kind = 'mega' and c.id <> {competitionId} and c.ends_at < {before}
            order by c.ends_at desc limit {quizzes}
            """,
            row => new HeldEpisode(row.Instant("At"), row.IntArray("Winners")),
            ct);

    /// <summary>The Google quiz's episodes of its current cycle (none while it is in UAT), each with its winners; a Mega quiz's overall winners count as one more episode, at its end.</summary>
    private static async Task<List<HeldEpisode>> GoogleAsync(DbTx tx, CancellationToken ct)
    {
        var settings = new QuizSettings(await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Settings, ct));
        var held = new List<HeldEpisode>();
        if (settings.Str("mode") == "UAT" || settings.Values["episodes"] is not JsonObject episodes)
        {
            return held;
        }

        var winners = await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Winners, ct);
        foreach (var (number, episode) in episodes)
        {
            if (IndiaTime(QuizOverview.Text(episode?["start"])) is { } at)
            {
                held.Add(new HeldEpisode(at, winners[number] is JsonArray rows ? [.. rows.Select(TokenOf)] : []));
            }
        }

        if (!string.Equals(settings.Str("quiz_type"), Competition.Grand, StringComparison.OrdinalIgnoreCase) && IndiaTime(settings.Str("quiz_stop")) is { } end)
        {
            held.Add(new HeldEpisode(end, [.. new[] { winners["mega"], winners["mega_student"] }.OfType<JsonObject>().Select(TokenOf)]));
        }

        return held;
    }

    /// <summary>A settings date, which is India wall time unless it says otherwise.</summary>
    private static DateTimeOffset? IndiaTime(string? text) =>
        QuizAdmin.ParseSettingsDate(text) is not { } read ? null : read.Offset == TimeSpan.Zero ? read - QuizAdmin.WallOffset : read;

    private static int TokenOf(JsonNode? row) =>
        int.TryParse(row is JsonObject winner ? QuizOverview.Text(winner["token"]) : null, CultureInfo.InvariantCulture, out var token) ? token : 0;
}
