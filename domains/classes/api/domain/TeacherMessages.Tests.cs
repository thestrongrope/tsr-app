using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

/// <summary>TC-REP-R24-01. This Week builds the same texts in the app (hosts/app/test/features/reports/this_week_model_test.dart): the strings here are the ones it holds.</summary>
[TestFixture]
public sealed class TeacherMessagesTests
{
    private static readonly DateOnly PeriodEnd = new(2026, 12, 15);

    private static ReportItem Item(string status, DateOnly? date = null, string? subject = null) => new(1, status, date, null, null, subject, null, null, null);

    private static string Text(ClassReportSource source, string? finding, params ReportItem[] items) => TeacherMessages.For(source, "C1", finding, items, PeriodEnd);

    private static string Message(params string[] lines) => "Salaamun Alaikum\n\nClass Number: C1\n" + string.Join('\n', lines) + "\n\nTSR CC Team";

    [Test]
    public void A_form_not_filled_is_one_pending_form() =>
        Assert.That(Text(ClassReportSource.FormsNotFilled, "Form not submitted"), Is.EqualTo(Message("Pending C Form(s): 1")));

    [Test]
    public void Classes_not_held_and_low_attendance_say_what_the_row_says() =>
        Assert.Multiple(() =>
        {
            Assert.That(Text(ClassReportSource.ClassesNotHeld, "No class for 4 weeks"), Is.EqualTo(Message("No class for 4 weeks")));
            Assert.That(Text(ClassReportSource.LowAttendance, "Attendance 40%"), Is.EqualTo(Message("Attendance 40%")));
        });

    [Test]
    public void Each_subject_not_taught_is_a_line_with_its_weeks() =>
        Assert.That(
            Text(
                ClassReportSource.SubjectsNotTaught, "Arabic: not taught for 3 weeks; Aqaed: not taught for 2 weeks",
                Item("subject", subject: "Arabic"), Item("subject", subject: "Arabic"), Item("subject", subject: "Arabic"), Item("subject", subject: "Aqaed"), Item("subject", subject: "Aqaed")),
            Is.EqualTo(Message("Arabic not taught for 3 weeks", "Aqaed not taught for 2 weeks")));

    [Test]
    public void Late_forms_are_counted_in_the_approved_words() =>
        Assert.That(Text(ClassReportSource.LateForms, null, Item("late"), Item("late")), Is.EqualTo(Message("C Form(s) filled more than 3 days after class: 2")));

    [Test]
    public void Pending_work_is_the_pending_reminder_of_this_class()
    {
        var text = Text(
            ClassReportSource.PendingWork, null, Item("form", new(2026, 12, 7)), Item("form", new(2026, 12, 14)), Item("pending"), Item("conducted"), Item("skipped"));

        Assert.That(text, Is.EqualTo(Message("Pending C Form(s): 2", "7 Dec, 14 Dec", "Pending MCQ(s): 1")));
    }
}
