using NUnit.Framework;
using Tsr.Classes.Api.Domain;

namespace Tsr.Classes.Api.Features.ReportPendingNudge;

[TestFixture]
public sealed class ReportPendingNudgeTests
{
    private static PendingRules.PendingTeacher Teacher(params PendingRules.PendingClass[] classes) => new(5, "T", 0, 0, classes);

    private static readonly DateOnly PeriodEnd = new(2026, 12, 31);

    // The forms' dates are the days before the period's end, oldest first.
    private static PendingRules.PendingClass Class(int id, string code, int forms, int mcqs) => Dated(id, code, mcqs, [.. Enumerable.Range(0, forms).Select(i => PeriodEnd.AddDays(i - forms + 1))]);

    private static PendingRules.PendingClass Dated(int id, string code, int mcqs, params DateOnly[] dates) =>
        new(id, "L", code, dates.Length, mcqs, 0, 0, [.. dates.Select(PendingForms.Day)]);

    private static (string Title, string Body) Message(PendingRules.PendingTeacher teacher) => ReportPendingNudgeSlice.Message(teacher, PeriodEnd);

    private static string March(int day) => day.ToString(System.Globalization.CultureInfo.InvariantCulture) + " Mar";

    [Test]
    public void Each_class_is_a_block_with_its_number_and_what_is_pending()
    {
        var first = Dated(1, "A1", 2, new(2026, 12, 2), new(2026, 12, 9), new(2026, 12, 16));

        var (title, body) = Message(Teacher(first, Class(2, "B1", 1, 0), Class(3, "C1", 0, 1)));

        Assert.That(title, Is.EqualTo("Pending C Form Reminder"));
        Assert.That(body, Is.EqualTo(
            "Salaamun Alaikum\n\n"
            + "Class Number: A1\nPending C Form(s): 3\n2 Dec, 9 Dec, 16 Dec\nPending MCQ(s): 2\n\n"
            + "Class Number: B1\nPending C Form(s): 1\n31 Dec\n\n"
            + "Class Number: C1\nPending MCQ(s): 1\n\n"
            + "TSR CC Team"));
    }

    [Test]
    public void The_message_does_not_name_the_teacher()
    {
        var (title, body) = Message(new PendingRules.PendingTeacher(5, "Teacher A", 0, 0, [Class(1, "CLASS1", 1, 0)]));

        Assert.That(title + body, Does.Not.Contain("Teacher A"));
    }

    [Test]
    public void A_long_list_is_cut_to_500_characters_with_the_count_of_the_rest()
    {
        var classes = Enumerable.Range(1, 40).Select(i => Class(i, "CLASS-" + i, 4, 4)).ToArray();

        var (_, body) = Message(Teacher(classes));

        Assert.That(body.EnumerateRunes().Count(), Is.LessThanOrEqualTo(500));
        Assert.That(body, Does.Contain("\n\n…and ").And.Match(@"…and \d+ more classes \(\d+ forms\)\n\nTSR CC Team$"));
    }

    [Test]
    public void PCF_R2_all_the_dates_of_a_class_are_listed_oldest_first()
    {
        var (_, body) = Message(Teacher(Dated(1, "A1", 0, [.. Enumerable.Range(1, 11).Select(day => new DateOnly(2026, 3, day))])));

        Assert.That(body, Does.Contain("Pending C Form(s): 11\n" + string.Join(", ", Enumerable.Range(1, 11).Select(March)) + "\n\n"));
    }

    [Test]
    public void PCF_R2_more_dates_than_fit_give_as_many_as_do_and_the_number_of_the_rest()
    {
        var (_, body) = Message(Teacher(Class(1, "A1", 100, 1)));

        var lines = body.Split('\n');
        var listed = lines.Single(l => l.Contains(" and ", StringComparison.Ordinal));
        var shown = listed.Split(" and ")[0].Split(", ").Length;
        Assert.That(listed, Does.EndWith($" and {100 - shown} more"));
        Assert.That(body, Does.Contain("Pending C Form(s): 100\n").And.Contain("\nPending MCQ(s): 1\n"), "the cut class keeps its MCQ line");
        Assert.That(body.EnumerateRunes().Count(), Is.LessThanOrEqualTo(500).And.GreaterThan(480), "one more date would not fit");
    }

    [Test]
    public void PCF_R2_the_classes_left_out_are_counted_with_their_forms()
    {
        // 122 characters a block: three fit whole, the fourth is cut, the last two are left out.
        var classes = Enumerable.Range(1, 6).Select(i => Class(i, "CLASS-" + i, 10, 0)).ToArray();

        var (_, body) = Message(Teacher(classes));

        Assert.That(body.EnumerateRunes().Count(), Is.LessThanOrEqualTo(500));
        Assert.That(body, Does.EndWith("\n\n…and 2 more classes (20 forms)\n\nTSR CC Team"));
        Assert.That(body, Does.Contain("Class Number: CLASS-4\nPending C Form(s): 10\n").And.Not.Contain("CLASS-5"));
    }

    [Test]
    public void One_class_and_one_form_left_over_are_counted_in_the_singular()
    {
        // The code leaves no room for even one date of the second class.
        var classes = new[] { Class(1, new string('a', 340), 1, 0), Class(2, new string('b', 100), 1, 0) };

        var (_, body) = Message(Teacher(classes));

        Assert.That(body, Does.EndWith("31 Dec\n\n…and 1 more class (1 form)\n\nTSR CC Team"));
    }

    [Test]
    public void Classes_left_out_with_MCQs_only_have_no_count_of_forms()
    {
        var classes = Enumerable.Range(1, 40).Select(i => Class(i, "CLASS-" + i, 0, 1)).ToArray();

        var (_, body) = Message(Teacher(classes));

        Assert.That(body, Does.Match(@"\n\n…and \d+ more classes\n\nTSR CC Team$"));
    }

    [Test]
    public void PCF_R2_a_date_of_an_earlier_year_than_the_periods_last_day_carries_its_year()
    {
        var teacher = Teacher(Dated(1, "A1", 0, new(2025, 12, 30), new(2026, 1, 6)));

        var (_, body) = ReportPendingNudgeSlice.Message(teacher, new DateOnly(2026, 1, 20));

        Assert.That(body, Does.Contain("\n30 Dec 2025, 6 Jan\n"));
    }

    [Test]
    public void PCF_R4_a_teacher_with_only_an_MCQ_pending_is_reminded_of_the_MCQ_only()
    {
        var (_, body) = Message(Teacher(Class(1, "A1", 0, 1)));

        Assert.That(body, Is.EqualTo("Salaamun Alaikum\n\nClass Number: A1\nPending MCQ(s): 1\n\nTSR CC Team"));
    }
}
