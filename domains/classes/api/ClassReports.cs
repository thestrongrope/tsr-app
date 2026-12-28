using System.Globalization;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>Which question a class report asks.</summary>
public enum ClassReportSource
{
    McqSyllabus,
    PendingWork,
    FormsNotFilled,
    ClassesNotHeld,
    SubjectsNotTaught,
    LowAttendance,
    LateForms,
    ClassSummary,
    Conduction,
    Weekly,
    ClassSessions,
    SubjectsTaught,
    ActiveTeachers,

    /// <summary>Every class with its counts, for a report made of any figures.</summary>
    Figures,
}

/// <summary>
/// What a reader asks of a source. <paramref name="Gender"/> is null when none is asked. <paramref name="From"/> and <paramref name="To"/> (YYYY-MM-DD, as sent) choose the period of a source that lets the reader choose;
/// the others ignore them. <paramref name="OnlyClass"/> narrows the read to that class (below 1: none); null reads every class the reader may see.
/// </summary>
public sealed record ClassReportAsk(int? Gender, string? From, string? To, int? OnlyClass);

/// <summary>
/// A class the reader may see. <paramref name="Teacher"/> is null when the class has no teacher name. <paramref name="TeacherToken"/> and <paramref name="CanMessage"/> (the reader may be given the teacher's number) are for the server:
/// neither is ever part of an answer as it is, and no number is here.
/// </summary>
public sealed record ReportClass(int Id, string Code, string Level, string? Teacher, string Location, string? City, string? Country, int? TeacherToken, bool CanMessage);

/// <summary>
/// A class the report lists. <paramref name="Finding"/> is what the report says of it, for a source that says it in words; <paramref name="Figures"/> the whole numbers, by name, of a source that works them out itself
/// (an average or a share is not a count of items), and <paramref name="Words"/> its texts and dates (YYYY-MM-DD), by name. A class may be listed more than once (a row for each week).
/// <paramref name="Counts"/> are those of the source <see cref="ClassReportSource.Figures"/> only.
/// <paramref name="Classes"/> are the classes a row is about when it is not about one class (a teacher's); <paramref name="ClassId"/> is then the first of them.
/// </summary>
public sealed record ListedClass(
    int ClassId, string? Finding, IReadOnlyDictionary<string, int>? Figures = null, IReadOnlyDictionary<string, string?>? Words = null, IReadOnlyList<int>? Classes = null,
    ClassCounts? Counts = null);

/// <summary>One thing a figure counts: a date, a week, a session or an MCQ, by <paramref name="Status"/>. <paramref name="HeldOn"/> is the day of a week's session, whether it was held or not.</summary>
public sealed record ReportItem(
    int ClassId, string Status, DateOnly? Date, DateOnly? Until, int? Days, string? Subject, int? Present, int? Marked, McqItem? Mcq, string? Reason = null, int? Minutes = null, DateOnly? HeldOn = null,
    string? Quran = null);

/// <summary>A standard MCQ of a class.</summary>
public sealed record McqItem(string Code, string Topic, string Subject, string Lesson, string Name, DateTimeOffset? PublishedAt);

/// <summary>
/// One source for one reader. <paramref name="InScope"/> is every class the reader may see (by gender, level order, id); <paramref name="Listed"/> the classes the report shows, in its order;
/// <paramref name="From"/> and <paramref name="To"/> the period in force (null: none). <paramref name="Complete"/> is false when a query stopped at its row cap, so this is not the whole answer.
/// </summary>
public sealed record ClassReportData(
    int Gender, IReadOnlyList<int> GenderChoices, DateOnly? From, DateOnly? To, IReadOnlyList<ReportClass> InScope, IReadOnlyList<ListedClass> Listed, IReadOnlyList<ReportItem> Items, bool Complete);

/// <summary>The data, or why there is none: the reader has no access, or the dates are refused (<paramref name="Invalid"/>).</summary>
public sealed record ClassReportResult(ClassReportData? Data, bool NoAccess, string? Invalid);

/// <summary>The message to one class's teacher. <paramref name="Number"/> is null when the reader may not have it.</summary>
public sealed record TeacherMessage(string ClassCode, string Text, int? TeacherToken, string? Number);

/// <summary>The message, or why there is none: <see cref="ClassReportResult"/>'s reasons, data that is not whole, or (nothing else said) a class that is not in the reader's report.</summary>
public sealed record TeacherMessageResult(TeacherMessage? Message, bool NoAccess, string? Invalid, bool Complete);

/// <summary>
/// The class data that classes publishes to the saved reports. The scope is applied here, once for every source (the gender lock, <c>reports:read</c>, then an assigned-only <c>classes:read</c>), and the loaders are
/// those of the reports these replace (PendingReport, WeekReview, McqAdherence): the caller only filters, counts and orders.
/// A class is given once, also when two accounts hold its teacher's number and the loaders return it twice (the old reports list it twice); such a teacher's number is never given, because whose it is cannot be told.
/// </summary>
public sealed partial class ClassReports
{
    private const int MaxClasses = 20000;

    private static readonly IReadOnlyDictionary<int, string> NoMobiles = new Dictionary<int, string>();

    private readonly NpgsqlDataSource _db;
    private readonly Permissions _permissions;
    private readonly TimeProvider _clock;

    internal ClassReports(NpgsqlDataSource db, Permissions permissions, TimeProvider clock)
    {
        _db = db;
        _permissions = permissions;
        _clock = clock;
    }

    private sealed record Days(DateOnly From, DateOnly To);

    private sealed record PlaceRow(int Id, string? City, string? Country);

    /// <summary>Whether the source has a message to a class's teacher: the weekly check's do.</summary>
    public static bool HasMessage(ClassReportSource source) => source is ClassReportSource.PendingWork or ClassReportSource.FormsNotFilled
        or ClassReportSource.ClassesNotHeld or ClassReportSource.SubjectsNotTaught or ClassReportSource.LowAttendance or ClassReportSource.LateForms;

    /// <summary>Whether the reader may open the reports at all: the refusal <see cref="ReadAsync"/> gives when no gender is asked for.</summary>
    public async Task<bool> MayReadAsync(Caller caller, CancellationToken ct) =>
        (await ReportScope.OpenAsync(asked: null, _permissions, caller, ct)).Scope is not null;

    public async Task<ClassReportResult> ReadAsync(ClassReportSource source, Caller caller, ClassReportAsk ask, CancellationToken ct) =>
        (await OpenAsync(source, caller, ask, ct)).Result;

    /// <summary>
    /// The message to the teacher of the one class of <paramref name="ask"/> (<see cref="ClassReportAsk.OnlyClass"/>, 1 or more), read again as it is now, with the number only when the reader may see it.
    /// Only for a source of <see cref="HasMessage"/>.
    /// </summary>
    public async Task<TeacherMessageResult> MessageAsync(ClassReportSource source, Caller caller, ClassReportAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var (result, mobiles) = await OpenAsync(source, caller, ask with { OnlyClass = ask.OnlyClass ?? 0 }, ct);
        if (result.Data is not { } data)
        {
            return new TeacherMessageResult(null, result.NoAccess, result.Invalid, Complete: true);
        }

        var listed = data.Listed.FirstOrDefault(l => l.ClassId == ask.OnlyClass);
        if (listed is null || !data.Complete)
        {
            return new TeacherMessageResult(null, NoAccess: false, null, data.Complete);
        }

        var of = data.InScope.Single(c => c.Id == listed.ClassId);
        var text = TeacherMessages.For(source, of.Code, listed.Finding, [.. data.Items.Where(i => i.ClassId == of.Id)], data.To!.Value);
        var number = of.CanMessage ? mobiles[of.TeacherToken!.Value] : null;
        return new TeacherMessageResult(new TeacherMessage(of.Code, text, of.TeacherToken, number), NoAccess: false, null, Complete: true);
    }

    // The numbers stay here: they never go into the data.
    private async Task<(ClassReportResult Result, IReadOnlyDictionary<int, string> Mobiles)> OpenAsync(ClassReportSource source, Caller caller, ClassReportAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var (scope, _) = await ReportScope.OpenAsync(ask.Gender == 2 ? "2" : null, _permissions, caller, ct);
        if (scope is null)
        {
            return (new ClassReportResult(null, NoAccess: true, null), NoMobiles);
        }

        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var (days, invalid) = PeriodOf(source, ask, today);
        if (invalid is not null)
        {
            return (new ClassReportResult(null, NoAccess: false, invalid), NoMobiles);
        }

        var ids = await IdsAsync(scope, caller, ask.OnlyClass, ct);
        var (inScope, mobiles) = await InScopeAsync(source, caller, ids, ct);
        var found = await FindAsync(source, ids, inScope, scope.Gender, days, today, ct);
        if (ask.OnlyClass is int one && found.Listed.Count > 0)
        {
            // Read for one class only: every class's sessions of a year would be far more than a screen needs.
            found = source switch
            {
                ClassReportSource.ClassSummary => found with { Items = await ClassFigures.SummaryItemsAsync(_db, _permissions, caller, one, days!.From, days.To, today, ct) },
                ClassReportSource.ClassSessions => found with { Items = await ClassLists.SessionItemsAsync(_db, _permissions, caller, one, days!.From, days.To, today, ct) },
                _ => found,
            };
        }

        var locked = (await _permissions.ReachAsync(caller, "reports:read", ct)).GenderLock;
        var data = new ClassReportData(scope.Gender, locked is int only ? [only] : [1, 2], days?.From, days?.To, inScope, found.Listed, found.Items, found.Complete);
        return (new ClassReportResult(data, NoAccess: false, null), mobiles);
    }

    private static (Days? Days, string? Invalid) PeriodOf(ClassReportSource source, ClassReportAsk ask, DateOnly today)
    {
        switch (source)
        {
            case ClassReportSource.McqSyllabus or ClassReportSource.ActiveTeachers:
                return (null, null);
            case ClassReportSource.PendingWork or ClassReportSource.LateForms or ClassReportSource.ClassSummary or ClassReportSource.ClassSessions or ClassReportSource.SubjectsTaught
                or ClassReportSource.Figures:
                var (period, invalid) = PendingReport.PeriodOf(ask.From, ask.To, null, null, today);
                return period is null ? (null, invalid) : (new Days(period.FromDay, period.ToDay), null);
            case ClassReportSource.Conduction or ClassReportSource.Weekly:
                return WeeksOf(ask, today);
            default:
                var (min, max) = ReportCalendar.LastWhole(today);
                return (new Days(min, max), null);
        }
    }

    // The last four completed weeks, or the whole weeks (Sunday to Saturday) of the days chosen.
    private static (Days? Days, string? Invalid) WeeksOf(ClassReportAsk ask, DateOnly today)
    {
        if (ask.From is null && ask.To is null)
        {
            var (first, last) = ReportCalendar.LastWhole(today);
            return (new Days(first.AddDays(-21), last), null);
        }

        var (period, invalid) = PendingReport.PeriodOf(ask.From, ask.To, null, null, today);
        if (period is null)
        {
            return (null, invalid);
        }

        // The first and last weeks a date can hold are cut short.
        var from = Math.Max(DateOnly.MinValue.DayNumber, period.FromDay.DayNumber - (int)period.FromDay.DayOfWeek);
        var to = Math.Min(DateOnly.MaxValue.DayNumber, period.ToDay.DayNumber + 6 - (int)period.ToDay.DayOfWeek);
        return (new Days(DateOnly.FromDayNumber(from), DateOnly.FromDayNumber(to)), null);
    }

    // 0 means every class to ClassIdsAsync, so a class below 1 is none here.
    private async Task<int[]> IdsAsync(ReportScope scope, Caller caller, int? onlyClass, CancellationToken ct) =>
        onlyClass < 1 ? [] : await ReportScope.KeepAssignedAsync(await scope.ClassIdsAsync(_db, onlyClass ?? 0, ct), _permissions, caller, ct);

    private async Task<(IReadOnlyList<ReportClass> Classes, IReadOnlyDictionary<int, string> Mobiles)> InScopeAsync(ClassReportSource source, Caller caller, int[] ids, CancellationToken ct)
    {
        var rows = await ReportClasses.ForIdsAsync(_db, ids, ct);
        var places = (await _db.ListAsync(
            $"""
            select id as "Id", city::text as "City", country::text as "Country" from classes.classes where id = any({ids}) limit {MaxClasses}
            """,
            r => new PlaceRow(r.Int("Id"), r.TextOrNull("City"), r.TextOrNull("Country")),
            ct)).ToDictionary(p => p.Id);

        // A class given twice has a teacher's number held by two accounts: the number's visibility and the number itself could come from different people.
        var shared = rows.GroupBy(c => c.Id).Where(g => g.Count() > 1).Select(g => g.First().Teacher).ToHashSet();
        var mobiles = !HasMessage(source)
            ? NoMobiles
            : await TeacherMobiles.LoadAsync(_db, _permissions, caller, [.. rows.Select(c => c.Teacher).Where(t => t > 0 && !shared.Contains(t)).Distinct()], ct);
        return ([.. rows.DistinctBy(c => c.Id).Select(c => new ReportClass(
            c.Id, c.Code, c.Level, c.TeacherName.Length == 0 ? null : c.TeacherName, c.Location, places.GetValueOrDefault(c.Id)?.City, places.GetValueOrDefault(c.Id)?.Country,
            c.Teacher > 0 ? c.Teacher : null, mobiles.ContainsKey(c.Teacher)))], mobiles);
    }

    private async Task<ClassFigures.Found> FindAsync(ClassReportSource source, int[] ids, IReadOnlyList<ReportClass> inScope, int gender, Days? days, DateOnly today, CancellationToken ct) => source switch
    {
        ClassReportSource.McqSyllabus => await McqSyllabusAsync(ids, inScope, ct),
        ClassReportSource.PendingWork => await PendingWorkAsync(ids, days!, today, ct),
        ClassReportSource.LateForms => await LateFormsAsync(ids, inScope, days!, ct),
        ClassReportSource.ClassSummary => await ClassFigures.SummaryAsync(_db, ids, days!.From, days.To, today, ct),
        ClassReportSource.Conduction => await ClassFigures.ConductionAsync(_db, ids, days!.From, days.To, ct),
        ClassReportSource.Weekly => await ClassFigures.WeeklyAsync(_db, ids, inScope, days!.From, days.To, ct),
        ClassReportSource.ClassSessions => await ClassLists.SessionsAsync(_db, ids, inScope, days!.From, days.To, ct),
        ClassReportSource.SubjectsTaught => await ClassLists.SubjectsAsync(_db, ids, days!.From, days.To, ct),
        ClassReportSource.ActiveTeachers => await ClassLists.TeachersAsync(_db, ids, gender, ct),
        ClassReportSource.Figures => await ClassFigures.CountsAsync(_db, ids, inScope, days!.From, days.To, today, ct),
        _ => Weekly(source, await WeekReview.LoadAsync(_db, ids, today, ct)),
    };

    private async Task<ClassFigures.Found> McqSyllabusAsync(int[] ids, IReadOnlyList<ReportClass> inScope, CancellationToken ct)
    {
        var items = await McqAdherence.ItemsAsync(_db, ids, ct);
        var withItems = items.Select(i => i.ClassId).ToHashSet();
        return new ClassFigures.Found([.. inScope.Where(c => withItems.Contains(c.Id)).Select(c => new ListedClass(c.Id, null))], [.. items.Select(ItemOf)], items.Count < McqAdherence.MaxItems);
    }

    // Teacher by teacher, as the pending report's download; then the MCQs behind its figures, of the classes it lists.
    private async Task<ClassFigures.Found> PendingWorkAsync(int[] ids, Days days, DateOnly today, CancellationToken ct)
    {
        var period = new PendingReport.Period(PendingReport.Month(days.From), PendingReport.Month(days.To), days.From, days.To, ByMonths: false);
        var teachers = await PendingReport.TeachersAsync(_db, ids, period, today, ct);
        var classes = teachers.SelectMany(t => t.Classes).DistinctBy(c => c.ClassId).ToList();
        var mcqs = await McqAdherence.ItemsAsync(_db, [.. classes.Select(c => c.ClassId)], ct);
        var forms = classes.SelectMany(c => c.Dates.Select(d => new ReportItem(c.ClassId, "form", DateOnly.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture), null, null, null, null, null, null)));
        return new ClassFigures.Found([.. classes.Select(c => new ListedClass(c.ClassId, null))], [.. forms, .. mcqs.Select(ItemOf)], mcqs.Count < McqAdherence.MaxItems);
    }

    // Most late forms first, then the class order (the sort is stable).
    private async Task<ClassFigures.Found> LateFormsAsync(int[] ids, IReadOnlyList<ReportClass> inScope, Days days, CancellationToken ct)
    {
        var (forms, complete) = await LateForms.LoadAsync(_db, ids, days.From, days.To, ct);
        var count = forms.CountBy(f => f.ClassId).ToDictionary(p => p.Key, p => p.Value);
        var listed = inScope.Where(c => count.ContainsKey(c.Id)).OrderByDescending(c => count[c.Id]).Select(c => new ListedClass(c.Id, null));
        var items = forms.Select(f => new ReportItem(f.ClassId, "late", f.On, f.Filled, f.Days, null, null, null, null));
        return new ClassFigures.Found([.. listed], [.. items], complete);
    }

    // The four lists of the weekly check are This Week's own, without any teacher's number.
    private static ClassFigures.Found Weekly(ClassReportSource source, WeekReview.Loaded review)
    {
        var screen = WeekReview.Assemble(review with { Classes = [.. review.Classes.DistinctBy(c => c.Id)] }, NoMobiles);
        return source switch
        {
            ClassReportSource.FormsNotFilled => new ClassFigures.Found(ListedWith(screen.Stages.Cform), [], review.Complete),
            ClassReportSource.ClassesNotHeld => NotHeld(screen, review),
            ClassReportSource.SubjectsNotTaught => NotTaught(screen, review),
            ClassReportSource.LowAttendance => Attendance(screen, review),
            _ => throw new InvalidOperationException("Not a weekly source: " + source),
        };
    }

    private static List<ListedClass> ListedWith(IEnumerable<ThisWeekRules.Row> rows) => [.. rows.Select(r => new ListedClass(r.ClassId, r.Detail))];

    private static ClassFigures.Found NotHeld(ThisWeekRules.Screen screen, WeekReview.Loaded review)
    {
        var rows = screen.Stages.Conduction.Where(r => r.Detail.Length > 0).ToList();
        var items = rows.SelectMany(r => review.Weeks.TakeLast(screen.Streaks[r.ClassId]).Select(w => new ReportItem(r.ClassId, "week", w.Start, w.End, null, null, null, null, null)));
        return new ClassFigures.Found(ListedWith(rows), [.. items], review.Complete);
    }

    private static ClassFigures.Found NotTaught(ThisWeekRules.Screen screen, WeekReview.Loaded review)
    {
        var rows = screen.Stages.Conduction.Where(r => r.Quiet.Count > 0).ToList();
        var listed = rows.Select(r => new ListedClass(
            r.ClassId, string.Join("; ", r.Quiet.Select(q => $"{Capital(q.Subject)}: not taught for {q.Weeks.ToString(CultureInfo.InvariantCulture)} weeks"))));
        var items = rows.SelectMany(r => r.Quiet.SelectMany(q =>
            review.Weeks.TakeLast(q.Weeks).Select(w => new ReportItem(r.ClassId, "subject", w.Start, w.End, null, Capital(q.Subject), null, null, null))));
        return new ClassFigures.Found([.. listed], [.. items], review.Complete);
    }

    private static ClassFigures.Found Attendance(ThisWeekRules.Screen screen, WeekReview.Loaded review)
    {
        var listed = screen.Stages.Attendance.Select(r => r.ClassId).ToHashSet();
        var items = review.Attendance.Where(a => listed.Contains(a.ClassId))
            .Select(a => new ReportItem(a.ClassId, "session", a.On, null, null, null, (int)a.Present, (int)a.Marked, null));
        return new ClassFigures.Found(ListedWith(screen.Stages.Attendance), [.. items], review.Complete);
    }

    private static string Capital(string subject) => char.ToUpperInvariant(subject[0]) + subject[1..];

    private static ReportItem ItemOf(McqAdherence.Item i) =>
        new(i.ClassId, i.Status, null, null, null, null, null, null, new McqItem(i.Code, i.Topic, i.Subject, i.Lesson, i.Name, i.PublishedAt));
}
