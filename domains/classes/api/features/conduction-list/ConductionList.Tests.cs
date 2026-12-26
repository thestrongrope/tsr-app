using NUnit.Framework;
using Tsr.Classes.Api.Domain;

namespace Tsr.Classes.Api.Features.ConductionList;

/// <summary>The period and filter the conduction list is asked with (issue 402); the rows they narrow are <c>db/tests/ConductionListFilterTests.cs</c>.</summary>
public sealed class ConductionListNarrowingTests
{
    [Test]
    public void Without_parameters_nothing_is_narrowed() =>
        Assert.That(
            ConductionListSlice.Narrow(null, null, null),
            Is.EqualTo(((ConductionListSlice.Narrowing?)new(DateOnly.MinValue, DateOnly.MaxValue, null), (string?)null)));

    [TestCase("2026-01-03", "2026-01-05", "0", "2026-01-03", "2026-01-05", 0)]
    [TestCase("2026-01-03", "2026-01-03", "1", "2026-01-03", "2026-01-03", 1)]
    public void A_period_and_a_filter_are_read(string from, string to, string conducted, string first, string last, int flag) =>
        Assert.That(
            ConductionListSlice.Narrow(from, to, conducted).Value,
            Is.EqualTo(new ConductionListSlice.Narrowing(ReportDates.ParseDay(first)!.Value, ReportDates.ParseDay(last)!.Value, flag)));

    [Test]
    public void Either_end_may_be_left_open()
    {
        var day = new DateOnly(2026, 1, 3);

        Assert.That(ConductionListSlice.Narrow("2026-01-03", null, null).Value, Is.EqualTo(new ConductionListSlice.Narrowing(day, DateOnly.MaxValue, null)));
        Assert.That(ConductionListSlice.Narrow(null, "2026-01-03", null).Value, Is.EqualTo(new ConductionListSlice.Narrowing(DateOnly.MinValue, day, null)));
    }

    [TestCase("2026-02-30", null, null, ReportDates.NotDates)]
    [TestCase(null, "yesterday", null, ReportDates.NotDates)]
    [TestCase("", null, null, ReportDates.NotDates)]
    [TestCase("2026-01-05", "2026-01-04", null, ReportDates.NotDates)]
    [TestCase(null, null, "2", "conducted must be 1 or 0")]
    [TestCase(null, null, "abc", "conducted must be 1 or 0")]
    [TestCase(null, null, "", "conducted must be 1 or 0")]
    public void A_bad_value_is_refused(string? from, string? to, string? conducted, string refusal) =>
        Assert.That(ConductionListSlice.Narrow(from, to, conducted), Is.EqualTo(((ConductionListSlice.Narrowing?)null, (string?)refusal)));
}
