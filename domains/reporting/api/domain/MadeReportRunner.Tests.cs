using NUnit.Framework;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

public sealed class MadeReportRunnerTests
{
    private static readonly ReportNarrowing Everything = new(null, null, null, null);

    private sealed record Of(int Id, string Level = "MIQDAD", string? Teacher = "Alif", int? Token = 1, string? City = "Pune", string? Country = "India", ClassCounts? Counts = null);

    private static ClassCounts Counts(int expected = 4, int filled = 4, int held = 4, long attended = 0, long marked = 0, int late = 0, McqCounts? mcqs = null) =>
        new(new HeldCounts(expected, filled, held, Math.Max(0, expected - filled), attended, marked, 0, 0, 0, 0, 0, 0, 0), late, mcqs);

    private static ClassReportData Data(params Of[] classes) => new(
        1, [1, 2], null, null, [.. classes.Select(c => new ReportClass(c.Id, "T-" + c.Id, c.Level, c.Teacher, "Hall", c.City, c.Country, c.Token, false))],
        [.. classes.Select(c => new ListedClass(c.Id, null, Counts: c.Counts ?? Counts()))], [], Complete: true);

    private static List<string> Run(string json, ClassReportData data, ReportNarrowing? by = null) =>
        [.. MadeReportRunner.Lines(MadeReportTests.Read(json), data, by ?? Everything).Select(l => string.Join('|', l.Cells.Select(c => c is PhpFloat f ? f.Value.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) : c?.ToString() ?? "-")))];

    [Test]
    public void TC_REP_R62_01_a_share_of_a_group_is_of_its_counts_and_never_an_average_of_percentages()
    {
        var data = Data(
            new Of(1, Counts: Counts(expected: 2, filled: 1, held: 1, attended: 1, marked: 2, mcqs: new(3, 2, 1))),
            new Of(2, Counts: Counts(expected: 10, filled: 12, held: 10, attended: 90, marked: 100, late: 3, mcqs: new(30, 0, 0))));

        // 91 of 102 is 89 (the average of 50 and 90 is 70); 2 of 33 is 6.1. Not filled is class by class: 1 and 0, not 12 less 13.
        Assert.That(
            Run("""{"columns":["attendance","heldOfExpected","heldOfForms","notFilled","students","late","mcqAdherence","mcqSkipped"],"groupBy":"level"}""", data),
            Is.EqualTo((string[])["MIQDAD|2|89|92|85|1|8|3|6.1|30"]));
    }

    [Test]
    public void TC_REP_R62_02_two_teachers_of_one_name_and_one_city_name_in_two_countries_are_apart()
    {
        var data = Data(
            new Of(1, Token: 1, City: "Hyderabad"), new Of(2, Token: 2, City: " hyderabad ", Country: "INDIA"), new Of(3, Token: 1, City: "Hyderabad", Country: "Pakistan"),
            new Of(4, Teacher: null, Token: 9, City: " ", Country: null), new Of(5, Teacher: null, Token: null, City: null, Country: "India"));

        Assert.That(Run("""{"columns":["held"],"groupBy":"teacher"}""", data), Is.EqualTo((string[])["Alif|2|8", "Alif|1|4", "-|2|8"]));
        Assert.That(Run("""{"columns":["held"],"groupBy":"city"}""", data), Is.EqualTo((string[])["Hyderabad, India|2|8", "Hyderabad, Pakistan|1|4", "-|2|8"]));
        Assert.That(Run("""{"columns":["held"],"groupBy":"country"}""", data), Is.EqualTo((string[])["India|3|12", "Pakistan|1|4", "-|1|4"]));
    }

    [Test]
    public void TC_REP_R61_01_only_the_rows_that_meet_every_condition_are_listed()
    {
        var data = Data(
            new Of(1, Counts: Counts(held: 1, attended: 1, marked: 3)), new Of(2, "SALMAN", Counts: Counts(held: 2, attended: 1, marked: 2)), new Of(3, City: "Lahore", Counts: Counts(held: 3, attended: 1, marked: 1)));

        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":2}]}""", data), Is.EqualTo((string[])["T-2", "T-3"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"held","is":"atMost","value":2}]}""", data), Is.EqualTo((string[])["T-1", "T-2"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"attendance","is":"equal","value":33}]}""", data), Is.EqualTo((string[])["T-1"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":2},{"field":"attendance","is":"atMost","value":50}]}""", data), Is.EqualTo((string[])["T-2"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"level","is":"oneOf","values":["salman"]}]}""", data), Is.EqualTo((string[])["T-2"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"city","is":"oneOf","values":["LAHORE","Delhi"]},{"field":"level","is":"oneOf","values":["SALMAN"]}]}""", data), Is.Empty);
    }

    [Test]
    public void TC_REP_R61_02_in_a_group_a_place_chooses_the_classes_and_a_figure_is_checked_on_the_group()
    {
        var data = Data(
            new Of(1, Token: 1, Counts: Counts(held: 1)), new Of(2, "SALMAN", Token: 1, Counts: Counts(held: 1)), new Of(3, Teacher: "Ba", Token: 2, Counts: Counts(held: 1)), new Of(4, "SALMAN", "Ba", 2, Counts: Counts(held: 0)));

        Assert.That(Run("""{"columns":["held"],"groupBy":"teacher","conditions":[{"field":"held","is":"atLeast","value":2}]}""", data), Is.EqualTo((string[])["Alif|2|2"]));
        Assert.That(Run("""{"columns":["held"],"groupBy":"teacher","conditions":[{"field":"level","is":"oneOf","values":["SALMAN"]}]}""", data), Is.EqualTo((string[])["Alif|1|1", "Ba|1|0"]));
        Assert.That(Run("""{"columns":["held"],"groupBy":"teacher"}""", data, new ReportNarrowing("SALMAN", null, null, null)), Is.EqualTo((string[])["Alif|1|1", "Ba|1|0"]));
        Assert.That(Run("""{"columns":[],"groupBy":"level","conditions":[{"field":"classes","is":"atLeast","value":3}]}""", data), Is.Empty);
    }

    [Test]
    public void TC_REP_R63_01_empty_cells_are_last_either_way_and_ties_are_in_class_order()
    {
        var data = Data(
            new Of(1, "SALMAN", "b", Counts: Counts(attended: 1, marked: 2)), new Of(2, "SALMAN", null, Counts: Counts()), new Of(3, "ABUZAR", "A", Counts: Counts(attended: 1, marked: 1)),
            new Of(4, "ABUZAR", "B", Counts: Counts(attended: 1, marked: 2)));

        Assert.That(Order("attendance", false), Is.EqualTo((string[])["T-1", "T-4", "T-3", "T-2"]));
        Assert.That(Order("attendance", true), Is.EqualTo((string[])["T-3", "T-1", "T-4", "T-2"]));
        Assert.That(Order("teacher", false), Is.EqualTo((string[])["T-3", "T-1", "T-4", "T-2"]));
        Assert.That(Order("teacher", true), Is.EqualTo((string[])["T-1", "T-4", "T-3", "T-2"]));
        Assert.That(Order("level", true), Is.EqualTo((string[])["T-3", "T-4", "T-1", "T-2"]));

        List<string> Order(string by, bool descending) =>
            [.. Run($$"""{"columns":["class","level","teacher","attendance"],"orderBy":"{{by}}","descending":{{(descending ? "true" : "false")}}}""", data).Select(l => l.Split('|')[0])];
    }

    [Test]
    public void TC_REP_R65_01_nothing_to_count_is_empty_and_meets_no_condition()
    {
        var data = Data(
            new Of(1, Counts: new ClassCounts(null, 0, null)), new Of(2, Counts: Counts(filled: 0, held: 0)), new Of(3, Counts: Counts(attended: 0, marked: 5, mcqs: new(2, 0, 0))));

        Assert.That(
            Run("""{"columns":["class","held","notFilled","heldOfExpected","heldOfForms","attendance","students","minutes","arabic","late","mcqPending","mcqAdherence"]}""", data),
            Is.EqualTo((string[])["T-1|-|-|-|-|-|-|-|-|0|-|-", "T-2|0|4|0|-|-|-|-|0|0|-|-", "T-3|4|0|100|100|0|0|-|0|0|0|0.0"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"attendance","is":"atMost","value":60}]}""", data), Is.EqualTo((string[])["T-3"]));
        Assert.That(Run("""{"columns":["class"],"conditions":[{"field":"held","is":"equal","value":0}]}""", data), Is.EqualTo((string[])["T-2"]));
        // A class with nothing to count adds nothing to its group, and a group of such classes has nothing either.
        Assert.That(Run("""{"columns":["held","mcqAdherence"],"groupBy":"level"}""", data), Is.EqualTo((string[])["MIQDAD|3|4|0.0"]));
        Assert.That(Run("""{"columns":["held","late"],"groupBy":"level"}""", data, new ReportNarrowing(null, "T-1", null, null)), Is.EqualTo((string[])["MIQDAD|1|-|0"]));
    }
}
