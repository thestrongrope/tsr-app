using System.Globalization;
using Npgsql;
using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// Class summary and Conduction for the saved reports (issue 504): the queries and the arithmetic of the two reports they replace (<see cref="SummaryRows"/>, <see cref="SummaryFigures"/>, <see cref="ConductionReport"/>),
/// with both shares, held of expected and held of the forms filled, in each. "Not filled" is never below 0, so that it is the number of dates behind it.
/// </summary>
internal static class ClassFigures
{
    internal sealed record Found(IReadOnlyList<ListedClass> Listed, IReadOnlyList<ReportItem> Items, bool Complete);

    public static async Task<Found> SummaryAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        var rows = await SummaryRows.ForDaysAsync(db, ids, from, to, today, ct);
        return new Found([.. rows.DistinctBy(r => r.Id).Select(r => new ListedClass(r.Id, null, FiguresOf(r)))], [], Complete: true);
    }

    /// <summary>What is behind the figures of one class: its sessions of the period, one item per subject taught, and the slot days without a form.</summary>
    public static async Task<IReadOnlyList<ReportItem>> SummaryItemsAsync(
        NpgsqlDataSource db, Permissions permissions, Caller caller, int classId, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        var period = await ClassSessionHistory.LoadPeriodAsync(db, permissions, caller, classId, from, to, today, ct);
        var sessions = period.Sessions.SelectMany(s => ItemsOf(classId, s));
        var notFilled = period.NotFilled.Select(d => new ReportItem(classId, "notFilled", DayOf(d), null, null, null, null, null, null));
        return [.. sessions, .. notFilled];
    }

    /// <summary>The class's weeks: a week with two sessions counts twice, as in the report this replaces.</summary>
    public static async Task<Found> ConductionAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var read = await ConductionReport.RowsAsync(db, ids, ReportCalendar.Weeks(from, to), ct);
        // A teacher's number held by two accounts gives every row twice.
        var rows = read.DistinctBy(r => (r.Id, r.From, r.SessionId)).ToList();
        var idOf = rows.DistinctBy(r => r.Class).ToDictionary(r => r.Class, r => r.Id);
        var listed = ConductionReport.Summarise(rows).Select(f => new ListedClass(idOf[f.Class], null, FiguresOf(f)));
        return new Found([.. listed], [.. rows.Select(ItemOf)], read.Count < ConductionReport.MaxRows);
    }

    private static Dictionary<string, int> FiguresOf(SummaryRows.Row row)
    {
        var f = SummaryFigures.Of(new SummaryFigures.Sums(
            row.Expected, row.Submitted, row.Conducted, row.Attended, row.Marked, row.DurationCount, row.Duration, row.Arabic, row.Aqaed, row.Ahkam, row.Akhlaq, row.Other));
        return new Dictionary<string, int>
        {
            ["expected"] = f.Expected, ["filled"] = row.Submitted, ["held"] = f.Conducted, ["notHeld"] = f.NotConducted, ["notFilled"] = Math.Max(0, f.NotFilled),
            ["heldOfExpected"] = f.PercentConduction, ["heldOfForms"] = Share(f.Conducted, row.Submitted), ["attendance"] = f.PercentAttendance,
            ["students"] = f.AvgStudents, ["minutes"] = f.AvgDuration,
            ["arabic"] = f.Arabic, ["aqaed"] = f.Aqaed, ["ahkam"] = f.Ahkam, ["akhlaq"] = f.Akhlaq, ["other"] = f.Other,
        };
    }

    private static Dictionary<string, int> FiguresOf(ConductionReport.ClassFigures f) => new()
    {
        ["weeks"] = f.Expected, ["held"] = f.Conducted, ["notHeld"] = f.NotConducted, ["notFilled"] = f.NotFilled,
        ["heldOfExpected"] = Share(f.Conducted, f.Expected), ["heldOfForms"] = f.PercentConduction, ["attendance"] = f.PercentAttendance,
    };

    private static int Share(int part, int whole) => whole == 0 ? 0 : (int)Math.Round(part * 100m / whole, MidpointRounding.AwayFromZero);

    private static IEnumerable<ReportItem> ItemsOf(int classId, ClassSessionHistory.Item s)
    {
        var day = DayOf(s.Date);
        yield return new ReportItem(classId, s.Held ? "held" : "notHeld", day, null, null, null, s.Present, s.Marked, null, s.Reason, s.Duration);
        foreach (var subject in s.Subjects)
        {
            var topic = subject switch
            {
                "arabic" => s.Arabic,
                "aqaed" => s.Aqaed,
                "ahkam" => s.Ahkam,
                "akhlaq" => s.Akhlaq,
                _ => s.Other,
            };
            yield return new ReportItem(classId, subject, day, null, null, topic.Length == 0 ? null : topic, null, null, null);
        }
    }

    // The week's days, and in Held the day of the session.
    private static ReportItem ItemOf(ConductionReport.Row r) => new(
        r.Id, r.Conducted switch { "Yes" => "held", "No" => "notHeld", _ => "notFilled" }, r.From, r.To, null, null, r.Attendance, null, null, r.Reason, r.Duration, r.ConductedOn);

    private static DateOnly DayOf(string day) => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
