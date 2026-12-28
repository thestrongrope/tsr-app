namespace Tsr.Reporting.Api.Domain;

/// <summary>The columns a made report may show, each with the rule it has in the ready-made report it comes from.</summary>
internal static class FigureCatalog
{
    /// <summary>The number of classes of a group. Only a grouped report has it.</summary>
    public const string Classes = "classes";

    private const string AsTheyStand = " As they stand now; the period does not change them.";

    /// <summary>The fields of a class.</summary>
    public static IReadOnlyList<ReportColumn> Fields { get; } =
    [
        Field("class", "Class", ClassField.Code), Field("level", "Level", ClassField.Level), Field("teacher", "Teacher", ClassField.Teacher), Field("city", "City", ClassField.City),
        Field("country", "Country", ClassField.Country),
    ];

    /// <summary>The figures that follow the period.</summary>
    private static readonly IReadOnlyList<ReportColumn> OfThePeriod =
    [
        .. ReportCatalog.ClassSummary.Columns.Where(c => c.Value is Figure).Select(c => c with { Behind = null }),
        ReportCatalog.FormsLate.Columns.Single(c => c.Key == "late") with { Value = new Figure(), Behind = null },
    ];

    private static readonly IReadOnlyList<ReportColumn> OfTheSyllabus =
    [
        Mcq("mcqExpected", "MCQs in the syllabus", "Every standard MCQ of the class's level and language."),
        Mcq("mcqConducted", "MCQs conducted", "Standard MCQs the class has published."),
        Mcq("mcqPending", "MCQs pending", "Standard MCQs the class has copied but not published."),
        Mcq("mcqSkipped", "MCQs skipped", "Standard MCQs the class has no active copy of."),
        new("mcqAdherence", "MCQ adherence", ColumnKind.Percent, new Figure(), "MCQs conducted as a percentage of MCQs in the syllabus, to one decimal." + AsTheyStand),
    ];

    /// <summary>The figures as the form offers them.</summary>
    public static IReadOnlyList<(string Title, IReadOnlyList<ReportColumn> Figures)> Groups { get; } =
        [("In the period", OfThePeriod), ("Standard MCQs, as they stand now", OfTheSyllabus)];

    public static IReadOnlyList<ReportColumn> Figures { get; } = [.. OfThePeriod, .. OfTheSyllabus];

    public static ReportColumn NumberOfClasses { get; } = new(Classes, "Classes", ColumnKind.Number, new Figure(), "Classes of the group that you may see, after the filters.");

    public static bool FollowsThePeriod(ReportColumn column) => OfThePeriod.Any(c => c.Key == column.Key);

    private static ReportColumn Field(string key, string label, ClassField field) => new(key, label, ColumnKind.Text, new FieldValue(field), null);

    private static ReportColumn Mcq(string key, string label, string rule) => new(key, label, ColumnKind.Number, new Figure(), rule + AsTheyStand);
}
