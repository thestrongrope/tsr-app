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
}

/// <summary>
/// What a reader asks of a source. <paramref name="Gender"/> is null when none is asked. <paramref name="From"/> and <paramref name="To"/> (YYYY-MM-DD, as sent) choose the period of a source that lets the reader choose;
/// the others ignore them. <paramref name="OnlyClass"/> narrows the read to that class (below 1: none); null reads every class the reader may see.
/// </summary>
public sealed record ClassReportAsk(int? Gender, string? From, string? To, int? OnlyClass);

/// <summary>A class the reader may see. <paramref name="Teacher"/> is null when the class has no teacher name.</summary>
public sealed record ReportClass(int Id, string Code, string Level, string? Teacher, string Location, string? City, string? Country);

/// <summary>A class the report lists. <paramref name="Finding"/> is what the report says of it, for a source that says it in words.</summary>
public sealed record ListedClass(int ClassId, string? Finding);

/// <summary>One thing a figure counts: a date, a week, a session or an MCQ, by <paramref name="Status"/>.</summary>
public sealed record ReportItem(int ClassId, string Status, DateOnly? Date, DateOnly? Until, int? Days, string? Subject, int? Present, int? Marked, McqItem? Mcq);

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

/// <summary>
/// The class data that classes publishes to the saved reports. The scope is applied here, once for every source (the gender lock, <c>reports:read</c>, then an assigned-only <c>classes:read</c>), and the loaders are
/// those of the reports these replace (PendingReport, WeekReview, McqAdherence): the caller only filters, counts and orders.
/// A class is given once, also when two accounts hold its teacher's number and the loaders return it twice (the old reports list it twice).
/// </summary>
public sealed class ClassReports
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

    private sealed record Found(IReadOnlyList<ListedClass> Listed, IReadOnlyList<ReportItem> Items, bool Complete);

    private sealed record PlaceRow(int Id, string? City, string? Country);

    public async Task<ClassReportResult> ReadAsync(ClassReportSource source, Caller caller, ClassReportAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var (scope, _) = await ReportScope.OpenAsync(ask.Gender == 2 ? "2" : null, _permissions, caller, ct);
        if (scope is null)
        {
            return new ClassReportResult(null, NoAccess: true, null);
        }

        var today = DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        var (days, invalid) = PeriodOf(source, ask, today);
        if (invalid is not null)
        {
            return new ClassReportResult(null, NoAccess: false, invalid);
        }

        var ids = await IdsAsync(scope, caller, ask.OnlyClass, ct);
        var inScope = await InScopeAsync(ids, ct);
        var found = await FindAsync(source, ids, inScope, days, today, ct);
        var locked = (await _permissions.ReachAsync(caller, "reports:read", ct)).GenderLock;
        var data = new ClassReportData(scope.Gender, locked is int only ? [only] : [1, 2], days?.From, days?.To, inScope, found.Listed, found.Items, found.Complete);
        return new ClassReportResult(data, NoAccess: false, null);
    }

    private static (Days? Days, string? Invalid) PeriodOf(ClassReportSource source, ClassReportAsk ask, DateOnly today)
    {
        switch (source)
        {
            case ClassReportSource.McqSyllabus:
                return (null, null);
            case ClassReportSource.PendingWork or ClassReportSource.LateForms:
                var (period, invalid) = PendingReport.PeriodOf(ask.From, ask.To, null, null, today);
                return period is null ? (null, invalid) : (new Days(period.FromDay, period.ToDay), null);
            default:
                var (min, max) = ReportCalendar.LastWhole(today);
                return (new Days(min, max), null);
        }
    }

    // 0 means every class to ClassIdsAsync, so a class below 1 is none here.
    private async Task<int[]> IdsAsync(ReportScope scope, Caller caller, int? onlyClass, CancellationToken ct) =>
        onlyClass < 1 ? [] : await ReportScope.KeepAssignedAsync(await scope.ClassIdsAsync(_db, onlyClass ?? 0, ct), _permissions, caller, ct);

    private async Task<IReadOnlyList<ReportClass>> InScopeAsync(int[] ids, CancellationToken ct)
    {
        var classes = await ReportClasses.ForIdsAsync(_db, ids, ct);
        var places = (await _db.ListAsync(
            $"""
            select id as "Id", city::text as "City", country::text as "Country" from classes.classes where id = any({ids}) limit {MaxClasses}
            """,
            r => new PlaceRow(r.Int("Id"), r.TextOrNull("City"), r.TextOrNull("Country")),
            ct)).ToDictionary(p => p.Id);
        return [.. classes.DistinctBy(c => c.Id).Select(c => new ReportClass(
            c.Id, c.Code, c.Level, c.TeacherName.Length == 0 ? null : c.TeacherName, c.Location, places.GetValueOrDefault(c.Id)?.City, places.GetValueOrDefault(c.Id)?.Country))];
    }

    private async Task<Found> FindAsync(ClassReportSource source, int[] ids, IReadOnlyList<ReportClass> inScope, Days? days, DateOnly today, CancellationToken ct) => source switch
    {
        ClassReportSource.McqSyllabus => await McqSyllabusAsync(ids, inScope, ct),
        ClassReportSource.PendingWork => await PendingWorkAsync(ids, days!, today, ct),
        ClassReportSource.LateForms => await LateFormsAsync(ids, inScope, days!, ct),
        _ => Weekly(source, await WeekReview.LoadAsync(_db, ids, today, ct)),
    };

    private async Task<Found> McqSyllabusAsync(int[] ids, IReadOnlyList<ReportClass> inScope, CancellationToken ct)
    {
        var items = await McqAdherence.ItemsAsync(_db, ids, ct);
        var withItems = items.Select(i => i.ClassId).ToHashSet();
        return new Found([.. inScope.Where(c => withItems.Contains(c.Id)).Select(c => new ListedClass(c.Id, null))], [.. items.Select(ItemOf)], items.Count < McqAdherence.MaxItems);
    }

    // Teacher by teacher, as the pending report's download; then the MCQs behind its figures, of the classes it lists.
    private async Task<Found> PendingWorkAsync(int[] ids, Days days, DateOnly today, CancellationToken ct)
    {
        var period = new PendingReport.Period(PendingReport.Month(days.From), PendingReport.Month(days.To), days.From, days.To, ByMonths: false);
        var teachers = await PendingReport.TeachersAsync(_db, ids, period, today, ct);
        var classes = teachers.SelectMany(t => t.Classes).DistinctBy(c => c.ClassId).ToList();
        var mcqs = await McqAdherence.ItemsAsync(_db, [.. classes.Select(c => c.ClassId)], ct);
        var forms = classes.SelectMany(c => c.Dates.Select(d => new ReportItem(c.ClassId, "form", DateOnly.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture), null, null, null, null, null, null)));
        return new Found([.. classes.Select(c => new ListedClass(c.ClassId, null))], [.. forms, .. mcqs.Select(ItemOf)], mcqs.Count < McqAdherence.MaxItems);
    }

    // Most late forms first, then the class order (the sort is stable).
    private async Task<Found> LateFormsAsync(int[] ids, IReadOnlyList<ReportClass> inScope, Days days, CancellationToken ct)
    {
        var (forms, complete) = await LateForms.LoadAsync(_db, ids, days.From, days.To, ct);
        var count = forms.CountBy(f => f.ClassId).ToDictionary(p => p.Key, p => p.Value);
        var listed = inScope.Where(c => count.ContainsKey(c.Id)).OrderByDescending(c => count[c.Id]).Select(c => new ListedClass(c.Id, null));
        var items = forms.Select(f => new ReportItem(f.ClassId, "late", f.On, f.Filled, f.Days, null, null, null, null));
        return new Found([.. listed], [.. items], complete);
    }

    // The four lists of the weekly check are This Week's own, without any teacher's number.
    private static Found Weekly(ClassReportSource source, WeekReview.Loaded review)
    {
        var screen = WeekReview.Assemble(review with { Classes = [.. review.Classes.DistinctBy(c => c.Id)] }, NoMobiles);
        return source switch
        {
            ClassReportSource.FormsNotFilled => new Found(ListedWith(screen.Stages.Cform), [], review.Complete),
            ClassReportSource.ClassesNotHeld => NotHeld(screen, review),
            ClassReportSource.SubjectsNotTaught => NotTaught(screen, review),
            ClassReportSource.LowAttendance => Attendance(screen, review),
            _ => throw new InvalidOperationException("Not a weekly source: " + source),
        };
    }

    private static List<ListedClass> ListedWith(IEnumerable<ThisWeekRules.Row> rows) => [.. rows.Select(r => new ListedClass(r.ClassId, r.Detail))];

    private static Found NotHeld(ThisWeekRules.Screen screen, WeekReview.Loaded review)
    {
        var rows = screen.Stages.Conduction.Where(r => r.Detail.Length > 0).ToList();
        var items = rows.SelectMany(r => review.Weeks.TakeLast(screen.Streaks[r.ClassId]).Select(w => new ReportItem(r.ClassId, "week", w.Start, w.End, null, null, null, null, null)));
        return new Found(ListedWith(rows), [.. items], review.Complete);
    }

    private static Found NotTaught(ThisWeekRules.Screen screen, WeekReview.Loaded review)
    {
        var rows = screen.Stages.Conduction.Where(r => r.Quiet.Count > 0).ToList();
        var listed = rows.Select(r => new ListedClass(
            r.ClassId, string.Join("; ", r.Quiet.Select(q => $"{Capital(q.Subject)}: not taught for {q.Weeks.ToString(CultureInfo.InvariantCulture)} weeks"))));
        var items = rows.SelectMany(r => r.Quiet.SelectMany(q =>
            review.Weeks.TakeLast(q.Weeks).Select(w => new ReportItem(r.ClassId, "subject", w.Start, w.End, null, Capital(q.Subject), null, null, null))));
        return new Found([.. listed], [.. items], review.Complete);
    }

    private static Found Attendance(ThisWeekRules.Screen screen, WeekReview.Loaded review)
    {
        var listed = screen.Stages.Attendance.Select(r => r.ClassId).ToHashSet();
        var items = review.Attendance.Where(a => listed.Contains(a.ClassId))
            .Select(a => new ReportItem(a.ClassId, "session", a.On, null, null, null, (int)a.Present, (int)a.Marked, null));
        return new Found(ListedWith(screen.Stages.Attendance), [.. items], review.Complete);
    }

    private static string Capital(string subject) => char.ToUpperInvariant(subject[0]) + subject[1..];

    private static ReportItem ItemOf(McqAdherence.Item i) =>
        new(i.ClassId, i.Status, null, null, null, null, null, null, new McqItem(i.Code, i.Topic, i.Subject, i.Lesson, i.Name, i.PublishedAt));
}
