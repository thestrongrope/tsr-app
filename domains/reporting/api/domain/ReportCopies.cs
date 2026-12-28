namespace Tsr.Reporting.Api.Domain;

/// <summary>The ready-made reports a person can start a report from: those whose every column is a figure of <see cref="FigureCatalog"/>. The copy lists the same classes with the same figures.</summary>
internal static class ReportCopies
{
    // Classes with nothing to count are not in these reports: a condition on a figure leaves them out.
    private static readonly IReadOnlyDictionary<string, MadeReport> Copies = new Dictionary<string, MadeReport>
    {
        [ReportCatalog.ClassSummary.Key] = new(
            [.. FigureCatalog.Fields.Take(3), .. ReportCatalog.ClassSummary.Columns.Where(c => c.Value is Figure).Select(c => Figure(c.Key))],
            [], [new FigureCondition(Figure("expected"), Comparison.AtLeast, 0)], GroupBy: null, OrderBy: null, Descending: false),
        [ReportCatalog.McqAdherence.Key] = new(
            [.. FigureCatalog.Fields.Take(3), Figure("mcqExpected"), Figure("mcqConducted"), Figure("mcqPending"), Figure("mcqSkipped"), Figure("mcqAdherence")],
            [], [new FigureCondition(Figure("mcqExpected"), Comparison.AtLeast, 1)], GroupBy: null, OrderBy: Figure("mcqAdherence"), Descending: false),
    };

    public static MadeReport? Of(string key) => Copies.GetValueOrDefault(key);

    private static ReportColumn Figure(string key) => FigureCatalog.Figures.Single(c => c.Key == key);
}
