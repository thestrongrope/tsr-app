using System.Globalization;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

// The pending report as data, for the screen (GET /reports/pending?gender&fromDay&toDay&from&to&level) and the download (its /download) -> {gender, from, to, levels, teachers[{teacherToken, teacher, notFilled, mcqPending, classes[{classId, level, class, notFilled, mcqPending, mcqConducted, mcqExpected, dates}]}], periodFrom, periodTo}:
// per teacher, the class dates with no form in the period (domain/PendingForms.cs) and the standard MCQs a teacher copied but did not conduct, teachers with something pending, most first.
// PHP: routes/reports.php api_require_pending_report (:785), mis.php pendingReport (:1453) and pendingByTeacher, classes.php getClassMcqAdherence (:1395, called once per class: about 200 queries).
// Queries: the class ids of the scope, the classes, the pending dates (PendingForms: 3), the MCQ figures of every class in one query (PHP: one per class): 6.
// Copied: the classes are those of PHP getAll (the reports:read reach, for an assigned-only classes:read only the assigned classes, a class must have a level; the teacher's name may be missing and is ""); the MCQ figures ignore the
// period: standard MCQs not deleted of the class's level and language (language 1 when the class has none), each counted once per row, conducted = a copy
// with a publish time, pending = a copy without one (copies deactivated are ignored, the latest copy of a code counts); the level narrows after `levels` is listed and the totals are recounted; teachers order by forms, MCQs pending, lower-case name.
// Deviations from PHP (issue 381): the forms are dates, not "slots minus sessions" over whole weeks; the period can be days, and with no parameter it is the 28 days to yesterday (PHP: last month and this month).

internal static class PendingReport
{
    internal sealed record Loaded(int Gender, Period Period, IReadOnlyList<string> Levels, IReadOnlyList<PendingRules.PendingTeacher> Teachers);

    /// <summary>
    /// The days a report covers. <see cref="From"/> and <see cref="To"/> are months MM-YYYY (as sent when <see cref="ByMonths"/>, else those of the first and last day);
    /// <see cref="FromDay"/> and <see cref="ToDay"/> are the days counted, the last never after yesterday unless the whole period is.
    /// </summary>
    internal sealed record Period(string From, string To, DateOnly FromDay, DateOnly ToDay, bool ByMonths);

    public static async Task<(Loaded? Report, IResult? Refusal)> OpenAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, Caller caller, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var (scope, refusal) = await ReportScope.OpenAsync(context, permissions, caller, ct);
        if (refusal is not null)
        {
            return (null, refusal);
        }

        var (period, invalid) = PeriodOf(
            ReportMonths.Param(context, "fromDay"), ReportMonths.Param(context, "toDay"), ReportMonths.Param(context, "from"), ReportMonths.Param(context, "to"), today);
        if (invalid is not null)
        {
            return (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, invalid));
        }

        return (await LoadAsync(scope!, period!, ReportScope.LevelOf(context), db, permissions, caller, today, ct), null);
    }

    /// <summary>
    /// The period asked for, or why it is refused (null is "not sent"). Days (both or neither, at most 366 apart) win over months; months (at most 12; one not sent is last month or this month) run from the first day
    /// of <paramref name="from"/> to the last of <paramref name="to"/>; neither is <see cref="PendingForms.Recent"/>.
    /// </summary>
    internal static (Period? Period, string? Refusal) PeriodOf(string? fromDay, string? toDay, string? from, string? to, DateOnly today)
    {
        if (fromDay is not null || toDay is not null)
        {
            return OfDays(fromDay, toDay, today);
        }

        if (from is null && to is null)
        {
            var recent = PendingForms.Recent(today);
            return (Counted(recent.Start, recent.End, today), null);
        }

        from ??= Month(new DateOnly(today.Year, today.Month, 1).AddMonths(-1));
        to ??= Month(today);
        var invalid = ReportMonths.Check(from, to, limitToTwelve: true);
        if (invalid is not null)
        {
            return (null, invalid);
        }

        var counted = Counted(FirstOfMonth(from), FirstOfMonth(to).AddMonths(1).AddDays(-1), today);
        return (counted with { From = from, To = to, ByMonths = true }, null);
    }

    private static (Period? Period, string? Refusal) OfDays(string? fromDay, string? toDay, DateOnly today)
    {
        if (fromDay is null || toDay is null)
        {
            return (null, ReportDates.NotDates);
        }

        var (range, refusal) = ReportDates.Check(fromDay, toDay, today, defaultDays: 0);
        return refusal is null ? (Counted(range!.FromDay, range.ToDay, today), null) : (null, refusal);
    }

    private static Period Counted(DateOnly first, DateOnly last, DateOnly today)
    {
        var yesterday = today.AddDays(-1);
        var end = last > yesterday && first <= yesterday ? yesterday : last;
        return new Period(Month(first), Month(end), first, end, ByMonths: false);
    }

    // A month already checked, MM-YYYY (a trailing newline passes, as in PHP).
    private static DateOnly FirstOfMonth(string month)
    {
        var key = ReportMonths.Key(month) - 1;
        return new DateOnly(key / 12, (key % 12) + 1, 1);
    }

    /// <summary>The report for a scope already opened and a period already checked (the nudge takes its period from its body); a level of "" narrows nothing.</summary>
    public static async Task<Loaded> LoadAsync(ReportScope scope, Period period, string level, NpgsqlDataSource db, Permissions permissions, Caller caller, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var ids = await ReportScope.KeepAssignedAsync(await scope.ClassIdsAsync(db, 0, ct), permissions, caller, ct);
        var teachers = await TeachersAsync(db, ids, period, today, ct);
        var levels = teachers.SelectMany(t => t.Classes).Select(c => c.Level).Distinct().ToList();
        return new Loaded(scope.Gender, period, levels, level.Length == 0 ? teachers : PendingRules.InLevel(teachers, level));
    }

    /// <summary>The teachers with something pending among the classes of <paramref name="ids"/>, which the caller has already narrowed to what the reader may see.</summary>
    public static async Task<List<PendingRules.PendingTeacher>> TeachersAsync(NpgsqlDataSource db, int[] ids, Period period, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(period);
        var classes = await ReportClasses.ForIdsAsync(db, ids, ct);
        var dates = await PendingForms.DatesAsync(db, ids, new MissingConductionRules.DateWindow(period.FromDay, period.ToDay), today, ct);
        var mcqs = (await McqAdherence.FiguresAsync(db, ids, ct)).ToDictionary(r => r.ClassId, r => new PendingRules.Mcq(r.Expected, r.Conducted, r.Pending));
        return PendingRules.Group(classes, dates, mcqs);
    }

    internal static string Month(DateOnly day) => day.ToString("MM-yyyy", CultureInfo.InvariantCulture);
}
