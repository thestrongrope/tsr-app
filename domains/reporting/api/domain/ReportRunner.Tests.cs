using NUnit.Framework;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

public sealed class ReportRunnerTests
{
    private static readonly ReportDefinition Report = ReportCatalog.McqAdherence;

    private sealed record Of(int Id, int Conducted, int Pending, int Skipped, string Level = "MIQDAD", string? Teacher = "Teacher A");

    private static List<ReportItem> Items(Of of) =>
        [.. Enumerable.Repeat("conducted", of.Conducted).Concat(Enumerable.Repeat("pending", of.Pending)).Concat(Enumerable.Repeat("skipped", of.Skipped))
            .Select((status, i) => new ReportItem(of.Id, status, null, null, null, null, null, null, new McqItem($"C{i}", "Topic", "Subject", "Lesson", $"Name {i}", null)))];

    // The classes in the source's order, each listed.
    private static ClassReportData Data(params Of[] classes) => new(
        1, [1, 2], null, null,
        [.. classes.Select(c => new ReportClass(c.Id, "T-" + c.Id, c.Level, c.Teacher, "Hall", null, null, null, false))],
        [.. classes.Select(c => new ListedClass(c.Id, null))],
        [.. classes.SelectMany(Items)],
        Complete: true);

    private static int[] Ids(IEnumerable<ReportLine> lines) => [.. lines.Select(l => l.ClassId)];

    [Test]
    public void A_line_counts_each_status_and_rounds_the_percentage_to_one_decimal()
    {
        var table = ReportRunner.Run(Report, Data(new Of(7, 2, 0, 1, Teacher: null)));

        var line = table.Lines.Single();
        Assert.That(line.Cells, Is.EqualTo(new object?[] { "T-7", "MIQDAD", null, 3, 2, 0, 1, new PhpFloat(66.7) }));
        Assert.That((line.ClassId, line.ClassCode, line.Location), Is.EqualTo((7, "T-7", "Hall")));
    }

    [Test]
    public void Lines_are_ordered_by_the_rounded_percentage_then_the_class_order()
    {
        // 2/3 and 667/1000 both show 66.7: the class order decides, not the unrounded value.
        var table = ReportRunner.Run(Report, Data(new Of(1, 667, 0, 333), new Of(2, 2, 0, 1), new Of(3, 0, 1, 0), new Of(4, 667, 0, 333)));

        Assert.That(Ids(table.Lines), Is.EqualTo((int[])[3, 1, 2, 4]));
    }

    [Test]
    public void The_levels_are_those_of_every_line_in_the_reports_order()
    {
        var table = ReportRunner.Run(Report, Data(new Of(1, 1, 0, 0, "SALMAN"), new Of(2, 0, 0, 1), new Of(3, 1, 0, 1, "SALMAN")));

        Assert.That(table.Levels, Is.EqualTo((string[])["MIQDAD", "SALMAN"]));
    }

    [TestCase(null, null, new[] { 3, 2, 1 })]
    [TestCase("miqdad", null, new[] { 3, 1 })]
    [TestCase(null, "t-2", new[] { 2 })]
    [TestCase(null, "ARCH", new[] { 3 })]
    [TestCase("MIQDAD", "t-2", new int[0])]
    public void Level_and_search_narrow_the_lines_by_class_code_or_teacher_ignoring_case(string? level, string? search, int[] expected)
    {
        var table = ReportRunner.Run(Report, Data(new Of(1, 1, 0, 0), new Of(2, 1, 0, 1, "SALMAN", null), new Of(3, 0, 0, 1, Teacher: "Archer")));

        Assert.That(Ids(ReportRunner.Filter(table, new ReportNarrowing(level, search, null, null))), Is.EqualTo(expected));
    }

    [TestCase("expected", 4)]
    [TestCase("conducted", 2)]
    [TestCase("pending", 1)]
    [TestCase("skipped", 1)]
    [TestCase("adherence", 4)]
    public void The_rows_behind_a_figure_are_the_ones_it_counts(string figure, int count)
    {
        var data = Data(new Of(1, 2, 1, 1), new Of(2, 5, 5, 5));

        var behind = ReportRunner.Behind(Report.Columns.Single(c => c.Key == figure).Behind!, data.Items, 1);

        Assert.That(behind, Has.Count.EqualTo(count));
        Assert.That(behind.Select(r => r.ClassId).Distinct(), Is.EqualTo((int[])[1]));
    }

    [Test]
    public void TC_REP_R12_01_every_figure_has_a_rule_and_no_field_of_a_class_has_one()
    {
        foreach (var column in ReportCatalog.All.SelectMany(d => d.Columns))
        {
            var fieldOfTheClass = column.Value is FieldValue { Field: not ClassField.Finding };
            Assert.That(column.Rule is null, Is.EqualTo(fieldOfTheClass), column.Key);
        }
    }
}
