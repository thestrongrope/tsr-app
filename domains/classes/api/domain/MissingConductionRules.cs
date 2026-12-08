using System.Globalization;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// PHP <c>web/api_conduction_report.php</c>: which dates a class was expected to meet and has no record for. Pure: the slice reads the rows and passes them in.
/// A date is covered by a record on that exact date (whatever it says), else by any record of the same ISO week that was conducted or was not conducted with a reason.
/// </summary>
internal static class MissingConductionRules
{
    public const int DefaultLeeway = 3;
    public const int MostLeeway = 3650;
    public const string BadDay = "from_date and to_date must be dates as YYYY-MM-DD";
    public const string BadLeeway = "leeway must be a whole number of days from 0 to 3650";

    private const int GentsId = 1;
    private const int LadiesId = 2;
    private const int DefaultWeeks = 3;
    private const int MostDays = 366;

    /// <summary>One session record of the window: its day, whether the class was held, and the reason given when it was not.</summary>
    internal sealed record Session(DateOnly On, bool Conducted, string? Reason);

    /// <summary>The days the report covers, both included.</summary>
    internal sealed record DateWindow(DateOnly Start, DateOnly End);

    /// <summary>
    /// PHP: the end is <c>to_date</c> else today minus the leeway, the start is <c>from_date</c> else three weeks before today. A date that is not a real day, a leeway out of range or a window over
    /// 366 days is refused (PHP throws on an impossible date and has no bound); a start after the end is an empty window, as in PHP. An empty value is absent.
    /// </summary>
    public static (DateWindow? Window, string? Refusal) Window(DateOnly today, int leeway, string? from, string? to)
    {
        if (leeway is < 0 or > MostLeeway)
        {
            return (null, BadLeeway);
        }

        var end = string.IsNullOrEmpty(to) ? today.AddDays(-leeway) : ReportDates.ParseDay(to);
        var start = string.IsNullOrEmpty(from) ? today.AddDays(-7 * DefaultWeeks) : ReportDates.ParseDay(from);
        if (start is null || end is null)
        {
            return (null, BadDay);
        }

        return end.Value.DayNumber - start.Value.DayNumber > MostDays
            ? (null, ReportDates.TooLong)
            : (new DateWindow(start.Value, end.Value), null);
    }

    /// <summary>PHP <c>(int) $_GET['leeway']</c>: the leading whole number, 0 for none; absent is three. A value too big for an int is out of range.</summary>
    public static int LeewayOf(string? text)
    {
        if (text is null)
        {
            return DefaultLeeway;
        }

        var number = Tsr.Shared.Api.PhpValue.IntOfText(text);
        return number is < int.MinValue or > int.MaxValue ? -1 : (int)number;
    }

    /// <summary>PHP: ladies only for the exact word "ladies", else gents.</summary>
    public static int GenderOf(string? text) => text == "ladies" ? LadiesId : GentsId;

    /// <summary>PHP: the requested level names (trimmed, upper case) that exist, in the order asked; none requested or none known means every level.</summary>
    public static IReadOnlyList<int> LevelIds(IReadOnlyDictionary<string, int> levelsByUpperName, string? requested)
    {
        var all = levelsByUpperName.Values.ToList();
        if (string.IsNullOrEmpty(requested))
        {
            return all;
        }

        var wanted = requested.Split(',')
            .Select(name => name.Trim().ToUpperInvariant())
            .Where(levelsByUpperName.ContainsKey)
            .Select(name => levelsByUpperName[name])
            .ToList();
        return wanted.Count == 0 ? all : wanted;
    }

    /// <summary>
    /// The expected dates with no cover, oldest first. Expected: each date from the later of the window start and the class start to the end, on a scheduled weekday (1 Monday to 7 Sunday).
    /// <paramref name="sessions"/> are the records of the window only, as PHP's query returns them. The window is at most a year, so the loop is bounded.
    /// </summary>
    public static IReadOnlyList<DateOnly> MissingDates(IReadOnlyCollection<int> scheduleDays, DateOnly windowStart, DateOnly end, DateOnly classStart, IReadOnlyList<Session> sessions)
    {
        var exact = sessions.Select(s => s.On).ToHashSet();
        var byWeek = sessions.ToLookup(s => WeekOf(s.On));
        var missing = new List<DateOnly>();
        for (var day = windowStart > classStart ? windowStart : classStart; day <= end; day = day.AddDays(1))
        {
            var expected = scheduleDays.Contains(ConductionRules.IsoWeekday(day));
            if (expected && !exact.Contains(day) && !byWeek[WeekOf(day)].Any(Covers))
            {
                missing.Add(day);
            }
        }

        return missing;
    }

    // PHP truthiness: a reason of "" or "0" is none.
    private static bool Covers(Session session) => session.Conducted || (session.Reason is not null and not "" and not "0");

    private static string WeekOf(DateOnly day)
    {
        var moment = day.ToDateTime(TimeOnly.MinValue);
        return string.Create(CultureInfo.InvariantCulture, $"{ISOWeek.GetYear(moment)}-{ISOWeek.GetWeekOfYear(moment)}");
    }
}
