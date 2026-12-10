using System.Globalization;

namespace Tsr.Notifications.Api.Domain;

/// <summary>The days a run covers, both ends included.</summary>
internal readonly record struct SendWindow(DateOnly From, DateOnly To);

/// <summary>
/// The days a reminder's run covers. Node: <c>notifier/window.js</c> <c>windowFor</c> (:35), <c>localDate</c> (:8), and <c>compute-window.js</c> <c>computeWindow</c> (:7). Pure: the caller passes the clock and the reminder's last window.
/// <c>to = today - leeway</c>; <c>from = min(to - 9, lastTo + 1)</c>. A same-week re-run covers the same days again (the once-a-day rule stops a duplicate message, not the window); skipped weeks extend it back to <c>lastTo + 1</c>.
/// <c>lastTo</c> is the <c>to_date</c> of the reminder's newest completed, non-dry run, which includes a rewind marker (an admin-made row whose error text starts "Rewind marker"): markers anchor the window on purpose.
/// </summary>
internal static class ReminderWindow
{
    /// <summary>window.js windowFor (:35). Null is the guard "from after to", which the formula cannot reach today.</summary>
    public static SendWindow? For(DateOnly today, int leewayDays, DateOnly? lastTo)
    {
        var to = today.AddDays(-leewayDays);
        var standard = to.AddDays(-9);
        var from = lastTo is { } last && last.AddDays(1) < standard ? last.AddDays(1) : standard;
        return Between(from, to);
    }

    /// <summary>window.js (:46): no window when the start is after the end.</summary>
    public static SendWindow? Between(DateOnly from, DateOnly to) => from > to ? null : new SendWindow(from, to);

    /// <summary>window.js localDate (:8): the calendar day of <paramref name="now"/> in the zone, not in UTC.</summary>
    /// <exception cref="RunProblem">The zone is not one this host knows (Node's <c>toLocaleDateString</c> throws; the run fails with this text).</exception>
    public static DateOnly Today(DateTimeOffset now, string timezone)
    {
        var zone = WallClock.Zone(timezone) ?? throw new RunProblem("The reminder's time zone is not one this server knows.");
        return DateOnly.FromDateTime(WallClock.Local(now, zone));
    }

    /// <summary>The window as the ISO text the report asks for (<c>YYYY-MM-DD</c>).</summary>
    public static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
