using System.Globalization;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// Where one quiz ends and the next begins. The winners document outlives its quiz until a new quiz's first download (or a delete-all) puts it away, so that "generate", which never replaces a winner, draws for the new quiz.
/// PHP has no such rule: its winners stayed until somebody deleted or redrew them.
/// </summary>
internal static class QuizCycle
{
    private static readonly string[] GeneratedStamps = ["winners_generated_at", "mega_winner_generated_at", "mega_student_winner_generated_at"];
    private static readonly string[] WinnerStampPrefixes = ["winners_", "mega_winner_", "mega_student_winner_", "min_score_percent_used"];

    /// <summary>
    /// The last draw was before this quiz's first episode started, and that episode has started. False when a date is unknown (never put winners away on a guess) and under <c>today_override</c>, where a rehearsal's dates are not the clock's.
    /// </summary>
    public static bool WinnersAreFromAnEarlierQuiz(QuizSettings settings, JsonObject timestamps, TimeProvider clock)
    {
        if (QuizAdmin.OverrideDate(settings) is not null || FirstStart(settings) is not { } start || QuizAdmin.WallLabelledUtc(clock) < start)
        {
            return false;
        }

        var draws = GeneratedStamps.Select(key => QuizAdmin.ParseSettingsDate(QuizOverview.Text(timestamps[key]))).OfType<DateTimeOffset>().ToList();
        return draws.Count > 0 && draws.All(draw => new DateTimeOffset(draw.DateTime, TimeSpan.Zero) < start);
    }

    public static void RemoveWinnerStamps(JsonObject timestamps)
    {
        foreach (var key in timestamps.Select(t => t.Key).Where(k => WinnerStampPrefixes.Any(p => k.StartsWith(p, StringComparison.Ordinal))).ToList())
        {
            timestamps.Remove(key);
        }
    }

    /// <summary>Appends every winner drawn (daily and Grand episodes, Mega, TSR Mega) to the replaced-winners record as <paramref name="kind"/>; a Mega entry as a one-element list. False when there was none.</summary>
    public static async Task<bool> ArchiveWinnersAsync(DbTx tx, string kind, string actor, TimeProvider clock, CancellationToken ct)
    {
        var winners = await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Winners, ct);
        var entries = winners.Where(e => e.Value is JsonArray { Count: > 0 } or JsonObject { Count: > 0 }).ToList();
        if (entries.Count == 0)
        {
            return false;
        }

        var at = QuizAdmin.Stamp(QuizAdmin.Wall(clock));
        var record = await QuizStateStore.LoadArrayAsync(tx, QuizStateStore.WinnersReplaced, ct);
        foreach (var (key, entry) in entries)
        {
            JsonNode episode = int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : key;
            JsonNode kept = entry is JsonObject ? new JsonArray(entry.DeepClone()) : entry!.DeepClone();
            record.Add((JsonNode)new JsonObject { ["at"] = at, ["by"] = actor, ["kind"] = kind, ["episode"] = episode, ["winners"] = kept });
        }

        await QuizStateStore.SaveAsync(tx, QuizStateStore.WinnersReplaced, record, clock, ct);
        return true;
    }

    private static DateTimeOffset? FirstStart(QuizSettings settings) =>
        settings.Values["episodes"] is JsonObject episodes ? episodes.Select(e => QuizAdmin.ParseSettingsDate(QuizOverview.Text(e.Value?["start"]))).Min() : null;
}
