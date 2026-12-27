using Tsr.Classes.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>The saved reports there are. Held in code; a change to what a report asks is a new version.</summary>
internal static class ReportCatalog
{
    private const string Conducted = "conducted";
    private const string Pending = "pending";
    private const string Skipped = "skipped";

    private static readonly IReadOnlyList<DetailColumn> McqColumns =
    [
        new("topic", "Topic", DetailField.Topic),
        new("subject", "Subject", DetailField.McqSubject),
        new("lesson", "Lesson", DetailField.Lesson),
        new("name", "Name", DetailField.Name),
        new("status", "Status", DetailField.Status),
    ];

    private static readonly Behind EveryMcq = new([Conducted, Pending, Skipped], McqColumns);

    public static ReportDefinition McqAdherence { get; } = new(
        "mcq-adherence",
        1,
        "MCQ adherence",
        "Which standard MCQs each class has conducted, lowest adherence first.",
        ClassReportSource.McqSyllabus,
        PeriodKind.None,
        [
            .. ClassColumns(),
            new("expected", "Expected", ColumnKind.Number, new Count(), "Every standard MCQ of the class's level and language.", EveryMcq),
            new("conducted", "Conducted", ColumnKind.Number, new Count(), "Expected MCQs the class has published.", new([Conducted], McqColumns)),
            new("pending", "Pending", ColumnKind.Number, new Count(), "Expected MCQs the class has copied but not published.", new([Pending], McqColumns)),
            new("skipped", "Skipped", ColumnKind.Number, new Count(), "Expected MCQs the class has no active copy of.", new([Skipped], McqColumns)),
            new("adherence", "Adherence %", ColumnKind.Percent, new PercentOf("conducted", "expected"), "Conducted as a percentage of Expected, to one decimal.", EveryMcq),
        ],
        "adherence",
        LevelsFromRows: true);

    private static ReportDefinition FormsNotFilled { get; } = Weekly(
        "forms-not-filled", "Forms not filled", "Classes with no form recorded in the last completed week.", ClassReportSource.FormsNotFilled,
        Words("No form of any kind was recorded for the class in the week shown (Sunday to Saturday); its schedule is not looked at. A class that has started and has no teacher on record is always listed.", null));

    private static ReportDefinition FormsLate { get; } = new(
        "forms-late", 1, "Forms filled late", "Classes with forms filled late, most first.", ClassReportSource.LateForms, PeriodKind.Last28Days,
        [
            .. ClassColumns(),
            new("late", "Filled late", ColumnKind.Number, new Count(), "Forms filled more than 3 days after the class's date, counted in days of the class's time zone.",
                new(["late"], [new("date", "Class date", DetailField.Date), new("filled", "Filled on", DetailField.Until), new("days", "Days", DetailField.Days)])),
        ],
        Order: null);

    private static ReportDefinition ClassesNotHeld { get; } = Weekly(
        "classes-not-held", "Classes not held", "Classes not held for two weeks or more, longest first.", ClassReportSource.ClassesNotHeld,
        Words(
            "Weeks in a row, up to the week shown (the last 9 are looked at), that count as not held; listed from 2.",
            new(["week"], [new("from", "From", DetailField.Date), new("to", "To", DetailField.Until)])));

    private static ReportDefinition SubjectsNotTaught { get; } = Weekly(
        "subjects-not-taught", "Subjects not taught", "Classes held in the last completed week that have not taught a subject for two weeks or more.", ClassReportSource.SubjectsNotTaught,
        Words(
            "Weeks in a row, up to the week shown (the last 9 are looked at), in which no class taught the subject; listed from 2, for classes held in that week.",
            new(["subject"], [new("subject", "Subject", DetailField.Subject), new("from", "From", DetailField.Date), new("to", "To", DetailField.Until)])));

    private static ReportDefinition LowAttendance { get; } = Weekly(
        "low-attendance", "Low attendance", "Classes with less than half of their marked students present in the last completed week.", ClassReportSource.LowAttendance,
        Words(
            "Students marked present as a share of all marked in the week shown; listed below 50%.",
            new(["session"], [new("date", "Date", DetailField.Date), new("present", "Present", DetailField.Present), new("marked", "Marked", DetailField.Marked)])));

    /// <summary>The reports as a reader's list shows them, in order. Every report there is stands on one shelf.</summary>
    public static IReadOnlyList<ReportShelf> Shelves { get; } =
    [
        new("Weekly check (new)",
        [
            new(FormsNotFilled, "Forms not filled", "Classes with no form for last week"),
            new(FormsLate, "Forms filled late", "Forms filled more than 3 days after the class"),
            new(ClassesNotHeld, "Classes not held", "Classes not held for 2 weeks or more"),
            new(SubjectsNotTaught, "Subjects not taught", "Subjects left out for 2 weeks or more"),
            new(LowAttendance, "Low attendance", "Classes below half attendance last week"),
            new(PendingWork(), "Pending work (new)", "Forms and MCQs still to do, class by class"),
        ]),
        new("Class reports (new)", [new(McqAdherence, "MCQ Adherence (new)", "The same figures from a saved report")]),
    ];

    public static IReadOnlyList<ReportDefinition> All { get; } = [.. Shelves.SelectMany(s => s.Reports).Select(r => r.Definition)];

    /// <summary>The report with this key, or null.</summary>
    public static ReportDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);

    private static ReportDefinition Weekly(string key, string title, string description, ClassReportSource source, ReportColumn finding) =>
        new(key, 1, title, description, source, PeriodKind.LastCompletedWeek, [.. ClassColumns(), finding], Order: null);

    // What the source says of the class; it opens when there is something to list.
    private static ReportColumn Words(string rule, Behind? behind) => new("finding", "Finding", ColumnKind.Text, new FieldValue(ClassField.Finding), rule, behind);

    private static ReportDefinition PendingWork() => new(
        "pending-work", 1, "Pending work", "Classes with class forms not filled or MCQs copied but not published.", ClassReportSource.PendingWork, PeriodKind.Last28Days,
        [
            .. ClassColumns(),
            new("notFilled", "Forms not filled", ColumnKind.Number, new Count(), "Scheduled class dates in the period with no form, unless another form of the same week (Monday to Sunday) says the class was held or why not.",
                new(["form"], [new("date", "Date", DetailField.Date)])),
            new("mcqPending", "MCQs pending", ColumnKind.Number, new Count(), "Standard MCQs copied but not published, as they stand now; the period does not change them.", new([Pending], McqColumns)),
            new("mcqConducted", "MCQs conducted", ColumnKind.Number, new Count(), "Standard MCQs the class has published, as they stand now.", new([Conducted], McqColumns)),
            new("mcqExpected", "MCQs in the syllabus", ColumnKind.Number, new Count(), "Every standard MCQ of the class's level and language.", EveryMcq),
        ],
        Order: null);

    // Every report starts with these.
    private static IEnumerable<ReportColumn> ClassColumns() =>
    [
        Field("class", "Class", ClassField.Code),
        Field("level", "Level", ClassField.Level),
        Field("teacher", "Teacher", ClassField.Teacher),
    ];

    private static ReportColumn Field(string key, string label, ClassField field) => new(key, label, ColumnKind.Text, new FieldValue(field), null);
}
