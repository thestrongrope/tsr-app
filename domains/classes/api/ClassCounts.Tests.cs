using NUnit.Framework;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

public sealed class ClassCountsTests
{
    /// <summary>2499 of 19993 is 12.4994%, which is 13 in Class summary because it rounds to four decimals first: the same number must come out here.</summary>
    [TestCase(2499, 19993)]
    [TestCase(1, 3)]
    [TestCase(2, 3)]
    [TestCase(1, 8)]
    public void The_shares_and_averages_are_those_of_class_summary(int attended, int marked)
    {
        var old = SummaryFigures.Of(new SummaryFigures.Sums(9, 8, 7, attended, marked, 3, 100, 1, 2, 3, 4, 5));

        var figures = new ClassCounts(new HeldCounts(9, 8, 7, 1, attended, marked, 3, 100, 1, 2, 3, 4, 5), 0, null).Figures();

        Assert.That(
            (figures["attendance"], figures["heldOfExpected"], figures["students"], figures["minutes"], figures["notHeld"]),
            Is.EqualTo(((object)old.PercentAttendance, (object)old.PercentConduction, (object)old.AvgStudents, (object)old.AvgDuration, (object)old.NotConducted)));
        Assert.That(figures["heldOfForms"], Is.EqualTo(88));
    }

    [Test]
    public void The_sum_adds_every_count()
    {
        var one = new ClassCounts(new HeldCounts(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13), 14, new McqCounts(15, 16, 17));

        Assert.That(
            ClassCounts.Sum([one, new ClassCounts(null, 1, null), one]),
            Is.EqualTo(new ClassCounts(new HeldCounts(2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 22, 24, 26), 29, new McqCounts(30, 32, 34))));
        Assert.That(ClassCounts.Sum([]), Is.EqualTo(new ClassCounts(null, 0, null)));
        Assert.That(one.Figures()["mcqAdherence"], Is.EqualTo(new PhpFloat(106.7)));
    }
}
