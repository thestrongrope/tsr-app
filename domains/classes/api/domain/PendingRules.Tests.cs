using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class PendingRulesTests
{
    private static PendingRules.ClassRow Row(int id, int teacher, string name, string level = "MIQDAD") => new(id, "C-" + id, level, teacher, name, string.Empty);

    private static readonly Dictionary<int, PendingRules.Mcq> NoMcq = [];

    private static Dictionary<int, IReadOnlyList<DateOnly>> Forms(params (int Class, int Count)[] counts) =>
        counts.ToDictionary(c => c.Class, c => (IReadOnlyList<DateOnly>)[.. Enumerable.Range(1, c.Count).Select(day => new DateOnly(2026, 3, day))]);

    private static readonly int[] OrderedTokens = [5, 3, 4, 2, 1];

    private static readonly string[] Names = ["First", ""];

    [Test]
    public void A_class_with_nothing_pending_is_left_out_and_a_teacher_without_classes_is_not_listed()
    {
        var teachers = PendingRules.Group([Row(1, 10, "Amir")], Forms(), new Dictionary<int, PendingRules.Mcq> { [1] = new(5, 5, 0) });

        Assert.That(teachers, Is.Empty);
    }

    [Test]
    public void Classes_are_grouped_under_their_teacher_with_the_totals_and_the_forms_counted_from_their_dates()
    {
        var notFilled = Forms((1, 2), (3, 4));
        var mcqs = new Dictionary<int, PendingRules.Mcq> { [2] = new(6, 2, 3) };

        var teachers = PendingRules.Group([Row(1, 10, "Amir"), Row(2, 10, "Amir"), Row(3, 20, "Bilal")], notFilled, mcqs);

        Assert.That(teachers.Select(t => (t.TeacherToken, t.Teacher, t.NotFilled, t.McqPending)), Is.EqualTo(new[] { (20, "Bilal", 4, 0), (10, "Amir", 2, 3) }));
        Assert.That(teachers[1].Classes.Select(c => (c.ClassId, c.NotFilled, c.McqPending, c.McqConducted, c.McqExpected)), Is.EqualTo(new[] { (1, 2, 0, 0, 0), (2, 0, 3, 2, 6) }));
    }

    [Test]
    public void A_class_carries_its_pending_dates_as_text_and_counts_them()
    {
        var teachers = PendingRules.Group([Row(1, 10, "Amir")], new Dictionary<int, IReadOnlyList<DateOnly>> { [1] = [new(2025, 12, 30), new(2026, 1, 6)] }, NoMcq);

        var only = teachers[0].Classes[0];
        Assert.That(only.Dates, Is.EqualTo((string[])["2025-12-30", "2026-01-06"]));
        Assert.That(only.NotFilled, Is.EqualTo(2));
    }

    [Test]
    public void Teachers_are_ordered_by_forms_then_mcqs_pending_then_lower_case_name_and_equal_ones_keep_their_first_seen_order()
    {
        var notFilled = Forms((1, 1), (2, 1), (3, 1), (4, 1), (5, 3));
        var mcqs = new Dictionary<int, PendingRules.Mcq> { [1] = new(1, 0, 1), [2] = new(1, 0, 2), [3] = new(1, 0, 2), [4] = new(1, 0, 2) };

        var teachers = PendingRules.Group([Row(1, 1, "zed"), Row(2, 2, "Bob"), Row(3, 3, "amy"), Row(4, 4, "Amy"), Row(5, 5, "Last")], notFilled, mcqs);

        Assert.That(teachers.Select(t => t.TeacherToken), Is.EqualTo(OrderedTokens), "3 forms; then 2 mcqs: amy, amy (3 before 4, first seen), Bob; then 1 mcq: zed");
    }

    [Test]
    public void A_teacher_takes_the_name_of_their_first_class_and_a_missing_name_is_empty()
    {
        var teachers = PendingRules.Group([Row(1, 10, "First"), Row(2, 10, "Second"), Row(3, 20, "")], Forms((1, 1), (2, 1), (3, 1)), NoMcq);

        Assert.That(teachers.Select(t => t.Teacher), Is.EqualTo(Names));
    }

    [Test]
    public void Narrowing_to_a_level_keeps_that_level_recounts_the_totals_drops_empty_teachers_and_keeps_the_order()
    {
        var notFilled = Forms((1, 5), (2, 1), (3, 2));
        var mcqs = new Dictionary<int, PendingRules.Mcq> { [2] = new(4, 0, 4) };
        var teachers = PendingRules.Group([Row(1, 10, "Amir", "SALMAN"), Row(2, 10, "Amir", "MIQDAD"), Row(3, 20, "Bilal", "SALMAN")], notFilled, mcqs);

        var narrowed = PendingRules.InLevel(teachers, "MIQDAD");

        Assert.That(narrowed.Select(t => (t.TeacherToken, t.NotFilled, t.McqPending, t.Classes.Count)), Is.EqualTo(new[] { (10, 1, 4, 1) }));
        Assert.That(PendingRules.InLevel(teachers, "salman"), Is.Empty, "the level is compared exactly");
        Assert.That(PendingRules.InLevel(teachers, "SALMAN").Select(t => (t.TeacherToken, t.NotFilled)), Is.EqualTo(new[] { (10, 5), (20, 2) }));
    }
}
