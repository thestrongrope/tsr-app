namespace Tsr.Access.Api.Domain;

/// <summary>The dates of a repeated meeting (issue 200, TEAM R22). The caller bounds <c>until</c> to a year after the first date.</summary>
internal static class Repeats
{
    private const string Weekly = "weekly";
    private const string Fortnightly = "fortnightly";
    private const string Monthly = "monthly";

    public static bool IsEvery(string every) => every is Weekly or Fortnightly or Monthly;

    public static IReadOnlyList<DateOnly> Dates(DateOnly first, string every, DateOnly until)
    {
        var dates = new List<DateOnly>();
        for (var date = first; date <= until; date = At(first, every, dates.Count))
        {
            dates.Add(date);
        }

        return dates;
    }

    // The nth date after the first, worked from the first, so that a short month does not move the later ones.
    private static DateOnly At(DateOnly first, string every, int n) => every switch
    {
        Weekly => first.AddDays(7 * n),
        Fortnightly => first.AddDays(14 * n),
        _ => SameWeekdayOfMonth(first, n),
    };

    // "The second Tuesday"; a month without a fifth one has its last.
    private static DateOnly SameWeekdayOfMonth(DateOnly first, int monthsLater)
    {
        var month = new DateOnly(first.Year, first.Month, 1).AddMonths(monthsLater);
        var toWeekday = ((int)first.DayOfWeek - (int)month.DayOfWeek + 7) % 7;
        var date = month.AddDays(toWeekday + (7 * ((first.Day - 1) / 7)));
        return date.Month == month.Month ? date : date.AddDays(-7);
    }
}
