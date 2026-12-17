using Npgsql;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The conduction forms a class has not filed: the slots expected in the window minus the sessions recorded in it (a class with no slot in the window has none), never below 0.
/// One rule for the pending report (its months) and for Home's reminder (the last <see cref="LookbackDays"/> days).
/// </summary>
internal static class PendingForms
{
    /// <summary>How far back Home's reminder looks (issue 329: older gaps are for the coordinator).</summary>
    internal const int LookbackDays = 15;

    /// <summary>Forms not filed per class id, from the summary rows (expected minus submitted; the report clamps at 0 when it groups).</summary>
    public static Dictionary<int, int> NotFilled(IEnumerable<SummaryRows.Row> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.ToDictionary(r => r.Id, r => r.Expected - r.Submitted);
    }

    /// <summary>Forms not filed in the <see cref="LookbackDays"/> days before <paramref name="today"/> (today is not counted: the class may not have met yet), per class id; classes with none are left out.</summary>
    public static async Task<Dictionary<int, int>> RecentAsync(NpgsqlDataSource db, int[] ids, DateOnly today, CancellationToken ct)
    {
        var rows = await SummaryRows.ForDaysAsync(db, ids, today.AddDays(-LookbackDays), today.AddDays(-1), today, ct);
        return NotFilled(rows).Where(p => p.Value > 0).ToDictionary(p => p.Key, p => p.Value);
    }
}
