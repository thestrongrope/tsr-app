namespace Tsr.Reporting.Api.Domain;

/// <summary>The saved reports there are. Held in code; a change to what a report asks is a new version.</summary>
internal static class ReportCatalog
{
    private const string Conducted = "conducted";
    private const string Pending = "pending";
    private const string Skipped = "skipped";

    public static ReportDefinition McqAdherence { get; } = new(
        "mcq-adherence",
        1,
        "MCQ adherence",
        "Which standard MCQs each class has conducted, lowest adherence first.",
        [
            Field("class", "Class", ClassField.Code),
            Field("level", "Level", ClassField.Level),
            Field("teacher", "Teacher", ClassField.Teacher),
            new("expected", "Expected", ColumnKind.Number, new CountAll(), "Every standard MCQ of the class's level and language.", [Conducted, Pending, Skipped]),
            new("conducted", "Conducted", ColumnKind.Number, new CountStatus(Conducted), "Expected MCQs the class has published.", [Conducted]),
            new("pending", "Pending", ColumnKind.Number, new CountStatus(Pending), "Expected MCQs the class has copied but not published.", [Pending]),
            new("skipped", "Skipped", ColumnKind.Number, new CountStatus(Skipped), "Expected MCQs the class has no active copy of.", [Skipped]),
            new("adherence", "Adherence %", ColumnKind.Percent, new PercentOf("conducted", "expected"), "Conducted as a percentage of Expected, to one decimal.", [Conducted, Pending, Skipped]),
        ],
        "adherence",
        [
            new("topic", "Topic", McqField.Topic),
            new("subject", "Subject", McqField.Subject),
            new("lesson", "Lesson", McqField.Lesson),
            new("name", "Name", McqField.Name),
            new("status", "Status", McqField.Status),
        ]);

    /// <summary>The report with this key, or null.</summary>
    public static ReportDefinition? Find(string key) => key == McqAdherence.Key ? McqAdherence : null;

    private static ReportColumn Field(string key, string label, ClassField field) => new(key, label, ColumnKind.Text, new FieldValue(field), null, []);
}
