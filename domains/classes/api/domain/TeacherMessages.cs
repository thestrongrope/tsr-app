using System.Globalization;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The WhatsApp message of a saved report to one class's teacher: the fixed words, built from what the report lists for that class. This Week builds its texts in the app (hosts/app, thisWeekMessage);
/// a C# and a Dart test hold the same strings. The pending report's is its reminder (<see cref="PendingMessage"/>).
/// </summary>
internal static class TeacherMessages
{
    /// <param name="finding">What the report says of the class in words (not held, low attendance).</param>
    /// <param name="items">The class's items, as the report counts them.</param>
    /// <param name="periodEnd">The last day of the period shown.</param>
    public static string For(ClassReportSource source, string classCode, string? finding, IReadOnlyList<ReportItem> items, DateOnly periodEnd) => source switch
    {
        ClassReportSource.FormsNotFilled => Text(classCode, "Pending C Form(s): 1"),
        ClassReportSource.ClassesNotHeld or ClassReportSource.LowAttendance => Text(classCode, finding!),
        ClassReportSource.SubjectsNotTaught => Text(classCode, NotTaught(items)),
        ClassReportSource.LateForms => Text(classCode, "C Form(s) filled more than 3 days after class: " + Number(items.Count(i => i.Status == "late"))),
        ClassReportSource.PendingWork => Reminder(classCode, items, periodEnd),
        _ => throw new InvalidOperationException("This report has no message: " + source),
    };

    private static string Text(string classCode, string lines) => PendingMessage.Around("Class Number: " + classCode + "\n" + lines);

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    // A line per subject: its items are the weeks in a row it was not taught.
    private static string NotTaught(IReadOnlyList<ReportItem> items) =>
        string.Join('\n', items.GroupBy(i => i.Subject).Select(weeks => $"{weeks.Key} not taught for {Number(weeks.Count())} weeks"));

    // The pending reminder of a teacher with this class only.
    private static string Reminder(string classCode, IReadOnlyList<ReportItem> items, DateOnly periodEnd)
    {
        string[] dates = [.. items.Where(i => i.Status == "form").Select(i => PendingForms.Day(i.Date!.Value))];
        var mcqs = items.Count(i => i.Status == "pending");
        var pending = new PendingRules.PendingClass(0, string.Empty, classCode, dates.Length, mcqs, 0, 0, dates);
        return PendingMessage.Of(new PendingRules.PendingTeacher(0, string.Empty, dates.Length, mcqs, [pending]), periodEnd).Body;
    }
}
