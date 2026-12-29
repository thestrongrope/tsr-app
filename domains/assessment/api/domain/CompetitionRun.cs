using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Everyone who entered a quiz of our own and what decides who can win it, read by the run report and the draw.</summary>
internal sealed record CompetitionField(
    IReadOnlyList<Entrant> Entrants,
    IReadOnlyDictionary<int, Profile> Profiles,
    IReadOnlyDictionary<int, string> LeftOut,
    IReadOnlyList<StoredWinner> Winners);

/// <summary>What a quiz admin sees of a running quiz: the numbers, the winners by prize, the left out members and why prizes stay undrawn.</summary>
internal static class CompetitionRun
{
    public static async Task<CompetitionField> FieldAsync(DbTx tx, StoredCompetition quiz, TimeProvider clock, CancellationToken ct)
    {
        var scores = await CompetitionEntryStore.ScoresAsync(tx, quiz.Id, ct);
        var leftOut = await CompetitionStanding.LeftOutAsync(tx, quiz, clock, ct);
        var profiles = await CompetitionEntryStore.ProfilesAsync(tx, [.. scores.Select(s => s.Token), .. leftOut.Keys], ct);
        var entrants = scores.Select(s => new Entrant(
            s.Token,
            CompetitionPlay.Passes(s.Correct, s.Questions, quiz.Settings.PassingPercent),
            profiles.TryGetValue(s.Token, out var held) && CompetitionPlay.HasNameAndCountry(held.Name, held.Country),
            profiles.TryGetValue(s.Token, out var profile) && CompetitionPlay.IsExcluded(quiz.Settings.ExcludedCountries, profile.Country),
            leftOut.ContainsKey(s.Token)));
        return new CompetitionField([.. entrants], profiles, leftOut, await CompetitionEntryStore.WinnersAsync(tx, quiz.Id, ct));
    }

    public static bool HasEnded(StoredCompetition quiz, TimeProvider clock) => clock.GetUtcNow() >= quiz.Settings.EndsAt;

    /// <summary>The report. <paramref name="drawing"/> is true for the answer of a draw, which explains undrawn prizes even when nobody was drawn at all.</summary>
    public static async Task<RunBody> ReportAsync(DbTx tx, StoredCompetition quiz, bool canReset, TimeProvider clock, bool drawing, CancellationToken ct)
    {
        var field = await FieldAsync(tx, quiz, clock, ct);
        var passing = field.Entrants.Where(e => e.Passed).Select(e => e.Token).ToHashSet();
        var canWin = CompetitionDraw.Candidates(field.Entrants).Count;
        var prizes = quiz.Settings.Prizes.Select((prize, i) => new RunPrize(
            i + 1,
            prize.Label!,
            prize.Winners ?? 0,
            [.. field.Winners.Where(w => w.Prize == i + 1).Select(w => new RunWinner(w.Place, w.Token, w.Name, w.City, passing.Contains(w.Token)))])).ToList();
        var ended = HasEnded(quiz, clock);
        var undrawn = prizes.Sum(p => Math.Max(0, p.Count - p.Winners.Count));
        var explain = ended && undrawn > 0 && (drawing || field.Winners.Count > 0);
        var leftOut = field.LeftOut
            .Where(l => field.Profiles.ContainsKey(l.Key))
            .OrderBy(l => l.Key)
            .Select(l => new RunLeftOut(l.Key, field.Profiles[l.Key].Name.UpperWords(), l.Value));
        return new RunBody(
            quiz.Id,
            quiz.Settings.Kind,
            quiz.State,
            quiz.Version,
            CompetitionBody.InIndia(quiz.Settings.EndsAt),
            field.Entrants.Count,
            passing.Count,
            canWin,
            ended,
            canReset && quiz.State == Competition.Testing,
            undrawn,
            field.Winners.Count(w => !passing.Contains(w.Token)),
            explain ? Undrawn(undrawn, field.Entrants.Count, passing.Count, canWin) : null,
            prizes,
            [.. leftOut]);
    }

    private static string Undrawn(int undrawn, int entries, int passed, int canWin)
    {
        var prizes = undrawn == 1 ? "1 prize stays" : string.Create(CultureInfo.InvariantCulture, $"{undrawn} prizes stay");
        var entered = entries == 1 ? "1 entry" : string.Create(CultureInfo.InvariantCulture, $"{entries} entries");
        return string.Create(CultureInfo.InvariantCulture, $"{prizes} undrawn: of {entered}, {passed} passed and {canWin} can win, and nobody wins twice.");
    }
}
