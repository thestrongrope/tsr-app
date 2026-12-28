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

    internal static ReportDefinition FormsLate { get; } = new(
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

    private static readonly DetailColumn OnDate = new("date", "Date", DetailField.Date);
    public const string ReasonKey = "reason";

    private static readonly DetailColumn Reason = new(ReasonKey, "Reason", DetailField.Reason);
    private static readonly DetailColumn Minutes = new("minutes", "Minutes", DetailField.Minutes);
    private static readonly DetailColumn Present = new("present", "Present", DetailField.Present);

    private static readonly IReadOnlyList<DetailColumn> WeekColumns =
        [new("from", "From", DetailField.Date), new("to", "To", DetailField.Until)];

    private static readonly DetailColumn SessionDay = new("on", "Class date", DetailField.HeldOn);

    private static readonly Behind HeldSessions = new(["held"], [OnDate, Minutes, Present, new("marked", "Marked", DetailField.Marked)]);
    private static readonly Behind HeldWeeks = new(["held"], [.. WeekColumns, SessionDay, Minutes, Present]);

    internal static ReportDefinition ClassSummary { get; } = new(
        "class-summary", 1, "Class summary", "How each class did over a period: classes held, attendance and the subjects taught.", ClassReportSource.ClassSummary, PeriodKind.Last28Days,
        [
            .. ClassColumns(),
            Number("expected", "Expected", "Scheduled classes in the period, while the class was running."),
            Number("filled", "Forms filled", "Class forms in the period, held or not."),
            Number("held", "Held", "Forms that say the class was held.", HeldSessions),
            Number("notHeld", "Not held", "Forms that say the class was not held.", new(["notHeld"], [OnDate, Reason])),
            Number("notFilled", "Not filled", "Expected less Forms filled, never below 0; each form covers the nearest scheduled date.", new(["notFilled"], [OnDate])),
            Share("heldOfExpected", "Held, of expected", "Held as a percentage of Expected."),
            Share("heldOfForms", "Held, of forms filled", "Held as a percentage of Forms filled; classes with no form are not looked at."),
            Share("attendance", "Attendance", "Students marked present as a percentage of all marked, in the classes held.", HeldSessions),
            Number("students", "Average students", "Students marked present for each class held."),
            Number("minutes", "Average minutes", "Average length of the classes held that have a length."),
            Taught("arabic", "Arabic"),
            Taught("aqaed", "Aqaed"),
            Taught("ahkam", "Ahkam"),
            Taught("akhlaq", "Akhlaq"),
            Taught("other", "Other"),
        ],
        Order: null);

    private static ReportDefinition Conduction { get; } = new(
        "conduction", 1, "Conduction", "The weeks each class was held, not held or has no form.", ClassReportSource.Conduction, PeriodKind.LastFourWeeks,
        [
            .. ClassColumns(),
            Number("weeks", "Weeks", "Weeks since the class started, Sunday to Saturday; a week with two forms counts twice."),
            Number("held", "Held", "Weeks with a form that says the class was held.", HeldWeeks),
            Number("notHeld", "Not held", "Weeks with a form that says the class was not held.", new(["notHeld"], [.. WeekColumns, SessionDay, Reason])),
            Number("notFilled", "Not filled", "Weeks with no form.", new(["notFilled"], WeekColumns)),
            Share("heldOfExpected", "Held, of expected", "Held as a percentage of Weeks."),
            Share("heldOfForms", "Held, of forms filled", "Held as a percentage of Held and Not held; weeks with no form are not looked at."),
            Share("attendance", "Attendance", "Average attendance of the weeks held as a percentage of the class's students today, extra students included.", HeldWeeks),
        ],
        Order: null);

    // The weeks are added at each run (ReportRunner.For).
    private static ReportDefinition WeekByWeek { get; } = new(
        "weekly", 1, "Weekly report", "Which classes were held, not held or have no form, week by week.", ClassReportSource.Weekly, PeriodKind.LastFourWeeks,
        [.. ClassColumns()], Order: null, Layout: ReportLayout.Weeks);

    private static ReportDefinition ClassSessions { get; } = new(
        "class-sessions", 1, "Class sessions", "How many sessions each class has recorded, and the last one.", ClassReportSource.ClassSessions, PeriodKind.Last28Days,
        [
            .. ClassColumns(),
            Number("sessions", "Sessions", "Every class form ever recorded, held or not; the period does not change it."),
            Number("period", "In the period", "Class forms in the period, held or not; the period ends yesterday at the latest.",
                new(["held", "notHeld"],
                [
                    OnDate, new("held", "Held", DetailField.Status), new("quran", "Quran", DetailField.Quran), new("subjects", "Subjects", DetailField.Subject), Minutes, Present,
                    new("marked", "Marked", DetailField.Marked), Reason,
                ])),
            new("lastOn", "Last session", ColumnKind.Date, new Words(), "The class date of the latest form, held or not; the period does not change it."),
            Text("quran", "Last Quran verse", "Surah and verse of the last session."),
            Text("arabic", "Last Arabic", "Arabic topic of the last session."),
            Text("aqaed", "Last Aqaed", "Aqaed topic of the last session."),
            Text("ahkam", "Last Ahkam", "Ahkam topic of the last session."),
            Text("akhlaq", "Last Akhlaq", "Akhlaq topic of the last session."),
            Text("other", "Last other", "Other topic of the last session."),
        ],
        Order: null);

    private static ReportDefinition SubjectsTaught { get; } = new(
        "subjects-taught", 1, "Subjects taught", "The subjects each class was taught, week by week.", ClassReportSource.SubjectsTaught, PeriodKind.Last28Days,
        [
            .. ClassColumns(),
            Text("week", "Week", "Monday to Sunday, for each week the class was held. Only the days inside the period count, so its first and last week may be incomplete."),
            new("heldOn", "Last held on", ColumnKind.Date, new Words(), "The last day of the week on which the class was held."),
            Topics("arabic", "Arabic"),
            Topics("aqaed", "Aqaed"),
            Topics("ahkam", "Ahkam"),
            Topics("akhlaq", "Akhlaq"),
            Topics("other", "Other"),
        ],
        Order: null, ScreenRows: 3_000);

    // A row is a teacher, so it starts with the teacher.
    private static ReportDefinition ActiveTeachers { get; } = new(
        "active-teachers", 1, "Active teachers", "Who is teaching, and the class each teacher attends.", ClassReportSource.ActiveTeachers, PeriodKind.None,
        [
            Text("teacher", "Teacher", "Teachers of active classes, by the teacher's own gender."),
            Text("level", "Highest level", "The highest level among the classes taught."),
            Number("classes", "Classes", "Active classes taught."),
            Text("teaches", "Teaches", "The classes taught, in level order. A filter keeps the teacher when one of them matches."),
            Text("attends", "Attends", "The classes the teacher is a student of."),
            Text("taughtBy", "Taught by", "The teachers of those classes."),
        ],
        Order: null);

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
        new("Class reports (new)",
        [
            new(ClassSummary, "Class summary (new)", "How each class did over a period, and what was taught"),
            new(Conduction, "Conduction (new)", "Weeks held, not held and not filled, class by class"),
            new(McqAdherence, "MCQ Adherence (new)", "The same figures from a saved report"),
            new(WeekByWeek, "Weekly report (new)", "Which classes were held, week by week"),
            new(ClassSessions, "Class sessions (new)", "How many sessions each class has, and the last one"),
            new(SubjectsTaught, "Subjects taught (new)", "What was taught, class by class and week by week"),
            new(ActiveTeachers, "Active teachers (new)", "The classes each teacher teaches and attends"),
        ]),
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

    // Every report of classes starts with these.
    private static IEnumerable<ReportColumn> ClassColumns() =>
    [
        Field("class", "Class", ClassField.Code),
        Field("level", "Level", ClassField.Level),
        Field("teacher", "Teacher", ClassField.Teacher),
    ];

    private static ReportColumn Number(string key, string label, string rule, Behind? behind = null) => new(key, label, ColumnKind.Number, new Figure(), rule, behind);

    // A whole percentage, as the source rounds it.
    private static ReportColumn Share(string key, string label, string rule, Behind? behind = null) => new(key, label, ColumnKind.Percent, new Figure(), rule, behind);

    private static ReportColumn Text(string key, string label, string rule) => new(key, label, ColumnKind.Text, new Words(), rule);

    private static ReportColumn Topics(string key, string subject) =>
        Text(key, subject, $"{subject} topics of the classes held in the week; \"Conducted\" when it was taught and no topic was written.");

    private static ReportColumn Taught(string key, string subject) =>
        Number(key, subject, $"Classes held in which {subject} was taught.", new([key], [OnDate, new("topic", "Topic", DetailField.Subject)]));

    private static ReportColumn Field(string key, string label, ClassField field) => new(key, label, ColumnKind.Text, new FieldValue(field), null);
}
