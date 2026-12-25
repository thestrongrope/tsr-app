using NUnit.Framework;
using Tsr.Classes.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

public sealed class ReportRunnerTests
{
    private static readonly ReportDefinition Report = ReportCatalog.McqAdherence;

    /// <summary>One class with this many conducted, pending and skipped MCQs.</summary>
    private static IEnumerable<McqSyllabusRow> Class(int id, int order, int conducted, int pending, int skipped, string level = "MIQDAD", string? teacher = "Teacher A") =>
        Enumerable.Repeat("conducted", conducted).Concat(Enumerable.Repeat("pending", pending)).Concat(Enumerable.Repeat("skipped", skipped))
            .Select((status, i) => new McqSyllabusRow(id, order, "T-" + id, level, teacher, "Hall", $"C{i}", "Topic", "Subject", "Lesson", $"Name {i}", status, null));

    private static int[] Ids(IEnumerable<ReportLine> lines) => [.. lines.Select(l => l.ClassId)];

    [Test]
    public void A_line_counts_each_status_and_rounds_the_percentage_to_one_decimal()
    {
        var table = ReportRunner.Run(Report, [.. Class(7, 0, 2, 0, 1, teacher: null)]);

        var line = table.Lines.Single();
        Assert.That(line.Cells, Is.EqualTo(new object?[] { "T-7", "MIQDAD", null, 3, 2, 0, 1, new PhpFloat(66.7) }));
        Assert.That((line.ClassId, line.ClassCode, line.Location), Is.EqualTo((7, "T-7", "Hall")));
    }

    [Test]
    public void Lines_are_ordered_by_the_rounded_percentage_then_the_class_order()
    {
        // 2/3 and 667/1000 both show 66.7: the class order decides, not the unrounded value.
        var table = ReportRunner.Run(Report, [.. Class(1, 0, 667, 0, 333), .. Class(2, 1, 2, 0, 1), .. Class(3, 2, 0, 1, 0), .. Class(4, 3, 667, 0, 333)]);

        Assert.That(Ids(table.Lines), Is.EqualTo((int[])[3, 1, 2, 4]));
    }

    [Test]
    public void The_levels_are_those_of_every_line_in_the_reports_order()
    {
        var table = ReportRunner.Run(Report, [.. Class(1, 0, 1, 0, 0, "SALMAN"), .. Class(2, 1, 0, 0, 1, "MIQDAD"), .. Class(3, 2, 1, 0, 1, "SALMAN")]);

        Assert.That(table.Levels, Is.EqualTo((string[])["MIQDAD", "SALMAN"]));
    }

    [TestCase(null, null, new[] { 3, 2, 1 })]
    [TestCase("miqdad", null, new[] { 3, 1 })]
    [TestCase(null, "t-2", new[] { 2 })]
    [TestCase(null, "ARCH", new[] { 3 })]
    [TestCase("MIQDAD", "t-2", new int[0])]
    public void Level_and_search_narrow_the_lines_by_class_code_or_teacher_ignoring_case(string? level, string? search, int[] expected)
    {
        var table = ReportRunner.Run(Report, [.. Class(1, 0, 1, 0, 0), .. Class(2, 1, 1, 0, 1, "SALMAN", null), .. Class(3, 2, 0, 0, 1, teacher: "Archer")]);

        Assert.That(Ids(ReportRunner.Filter(table, level, search)), Is.EqualTo(expected));
    }

    [TestCase("expected", 4)]
    [TestCase("conducted", 2)]
    [TestCase("pending", 1)]
    [TestCase("skipped", 1)]
    [TestCase("adherence", 4)]
    public void The_rows_behind_a_figure_are_the_ones_it_counts(string figure, int count)
    {
        McqSyllabusRow[] rows = [.. Class(1, 0, 2, 1, 1), .. Class(2, 1, 5, 5, 5)];

        var behind = ReportRunner.Behind(Report.Columns.Single(c => c.Key == figure), rows, 1);

        Assert.That(behind, Has.Count.EqualTo(count));
        Assert.That(behind.Select(r => r.ClassId).Distinct(), Is.EqualTo((int[])[1]));
    }

    [Test]
    public void TC_REP_R12_01_every_figure_has_a_rule_and_no_field_has_one()
    {
        foreach (var column in Report.Columns)
        {
            Assert.That(column.Rule is null, Is.EqualTo(column.Value is FieldValue), column.Key);
        }
    }
}
