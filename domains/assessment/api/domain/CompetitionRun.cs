using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Everyone who entered a quiz of our own and what decides who can win it, read by the run report and the draw.</summary>
internal sealed record CompetitionField(
    IReadOnlyList<EntryScore> Scores,
    IReadOnlyList<Entrant> Entrants,
    IReadOnlyDictionary<int, Profile> Profiles,
    IReadOnlyDictionary<int, string> LeftOut,
    IReadOnlyList<StoredWinner> Winners);

/// <summary>What a quiz admin sees of a running quiz: the numbers, the winners, the left out members and why prizes stay undrawn.</summary>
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
        return new CompetitionField(scores, [.. entrants], profiles, leftOut, await CompetitionEntryStore.WinnersAsync(tx, quiz.Id, ct));
    }

    public static bool HasEnded(StoredCompetition quiz, TimeProvider clock) => clock.GetUtcNow() >= quiz.Settings.EndsAt;

    /// <summary>A Grand quiz can be drawn once nobody else can enter it: it has ended, or its entries are closed.</summary>
    public static bool IsOver(StoredCompetition quiz, TimeProvider clock) => quiz.EntriesClosed || HasEnded(quiz, clock);

    /// <summary>The report. <paramref name="drawing"/> is true for the answer of a draw, which explains undrawn prizes even when nobody was drawn at all.</summary>
    public static async Task<RunBody> ReportAsync(DbTx tx, StoredCompetition quiz, bool canReset, TimeProvider clock, bool drawing, CancellationToken ct)
    {
        var field = await FieldAsync(tx, quiz, clock, ct);
        var passing = field.Entrants.Where(e => e.Passed).Select(e => e.Token).ToHashSet();
        var leftOut = field.LeftOut
            .Where(l => field.Profiles.ContainsKey(l.Key))
            .OrderBy(l => l.Key)
            .Select(l => new RunLeftOut(l.Key, field.Profiles[l.Key].Name.UpperWords(), l.Value));
        var warnings = await CompetitionWarnings.OfAsync(tx, [quiz.Id], clock, ct);
        var report = new RunBody(
            quiz.Id,
            quiz.Settings.Kind,
            quiz.State,
            quiz.Version,
            CompetitionBody.InIndia(quiz.Settings.EndsAt),
            field.Scores.Count,
            passing.Count,
            CompetitionDraw.Candidates(field.Entrants).Distinct().Count(),
            IsOver(quiz, clock),
            canReset && quiz.State == Competition.Testing,
            0,
            0,
            null,
            [],
            [.. leftOut],
            await CompetitionInvitedStore.ListAsync(tx, quiz.Id, ct),
            quiz.EntriesClosed,
            warnings.GetValueOrDefault(quiz.Id) ?? [],
            [],
            null,
            null,
            null,
            null,
            false,
            field.Winners.Count(w => !w.Published),
            field.Winners.Select(w => w.Id).DefaultIfEmpty().Max());
        return quiz.Settings.Kind == Competition.Mega
            ? CompetitionMegaReport.Fill(report, quiz, field, clock, drawing)
            : Grand(report, quiz, field, passing, drawing);
    }

    private static RunBody Grand(RunBody report, StoredCompetition quiz, CompetitionField field, HashSet<int> passing, bool drawing)
    {
        // A prize with winners keeps the name they were drawn for, also after the prizes were edited: the public page shows the same.
        var last = Math.Max(quiz.Settings.Prizes.Count, field.Winners.Select(w => w.Prize).DefaultIfEmpty().Max());
        var prizes = Enumerable.Range(1, last).Select(number =>
        {
            var prize = quiz.Settings.Prizes.ElementAtOrDefault(number - 1);
            var winners = field.Winners.Where(w => w.Prize == number).ToList();
            return new RunPrize(
                number,
                winners.Count > 0 ? CompetitionWinnersPage.LabelOf(quiz, winners[0]) : prize?.Label ?? string.Empty,
                prize?.Winners ?? winners.Count,
                [.. winners.Select(w => new RunWinner(w.Place, w.Token, w.Name, w.City, passing.Contains(w.Token)))]);
        }).ToList();
        var undrawn = prizes.Sum(p => Math.Max(0, p.Count - p.Winners.Count));
        var explain = report.DrawOffered && undrawn > 0 && (drawing || field.Winners.Count > 0);
        return report with
        {
            Prizes = prizes,
            Undrawn = undrawn,
            NoLongerPass = field.Winners.Count(w => !passing.Contains(w.Token)),
            Message = explain ? Undrawn(undrawn, report.Entries, report.Passed, report.CanWin) : null,
        };
    }

    private static string Undrawn(int undrawn, int entries, int passed, int canWin)
    {
        var prizes = undrawn == 1 ? "1 prize stays" : string.Create(CultureInfo.InvariantCulture, $"{undrawn} prizes stay");
        var entered = entries == 1 ? "1 entry" : string.Create(CultureInfo.InvariantCulture, $"{entries} entries");
        return string.Create(CultureInfo.InvariantCulture, $"{prizes} undrawn: of {entered}, {passed} passed and {canWin} can win, and nobody wins twice.");
    }
}
