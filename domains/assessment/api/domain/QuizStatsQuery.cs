using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>What the two statistics slices read the same way: the filter flags of the query string and the state documents (PHP stats.php reads the same five files for both pages).</summary>
internal sealed record StatsState(System.Text.Json.Nodes.JsonArray Scoreboard, long QuizDay, System.Text.Json.Nodes.JsonObject Winners, System.Text.Json.Nodes.JsonObject Participants, System.Text.Json.Nodes.JsonObject Timestamps);

internal static class QuizStatsQuery
{
    /// <summary>PHP truthiness of <c>$_GET[name]</c>: present and neither "" nor "0".</summary>
    public static bool Flag(HttpContext context, string name)
    {
        var values = context.Request.Query[name];
        return values.Count > 0 && values[^1] is { } text && text is not ("" or "0");
    }

    public static async Task<StatsState> LoadAsync(DbTx tx, CancellationToken ct) => new(
        await QuizStateStore.LoadArrayAsync(tx, QuizStateStore.Scoreboard, ct),
        await QuizStateStore.LoadQuizDayAsync(tx, ct),
        await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Winners, ct),
        await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Participants, ct),
        await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Timestamps, ct));
}
