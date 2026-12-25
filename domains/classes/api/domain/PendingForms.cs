using System.Globalization;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The dates whose conduction form a class has not filed, by the weekly reminder's rule (<see cref="MissingConductionRules.MissingDates"/>): one rule for Home, the pending report, its download and the coordinator's reminder.
/// A class counts from its first day (<c>started_on</c>, else its UTC creation day) to <c>shutdown_on</c> and <c>completed_on</c>, never later than yesterday; only a class with a member as its teacher.
/// Records are read from the Monday of the window's first week to the Sunday of its last, so a record of the same week covers a date at the window's edge.
/// </summary>
internal static class PendingForms
{
    /// <summary>The days Home, the report and the reminder cover unless a coordinator chooses others (issue 381, PCF-R6).</summary>
    internal const int LookbackDays = 28;

    private const int MaxClasses = 20000;
    private const int MaxSchedules = MaxClasses * 7;
    private const int MaxSessions = 1_000_000;

    private sealed record ClassDays(int Id, DateOnly First, DateOnly? Last);

    private sealed record ScheduleRow(int ClassId, int Day);

    private sealed record SessionRow(int ClassId, DateOnly On, bool Conducted, string? Reason);

    /// <summary>The <see cref="LookbackDays"/> days before <paramref name="today"/>: today is not counted, the class may not have met yet.</summary>
    public static MissingConductionRules.DateWindow Recent(DateOnly today) => new(today.AddDays(-LookbackDays), today.AddDays(-1));

    /// <summary>A date as the answers give it, 'YYYY-MM-DD'.</summary>
    public static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The pending dates per class id, oldest first; a class with none is absent. The window is at most a year. Three queries, whatever the number of classes.</summary>
    public static async Task<Dictionary<int, IReadOnlyList<DateOnly>>> DatesAsync(NpgsqlDataSource db, int[] ids, MissingConductionRules.DateWindow window, DateOnly today, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(window);
        var yesterday = today.AddDays(-1);
        var end = window.End < yesterday ? window.End : yesterday;
        if (window.Start > end)
        {
            return [];
        }

        var classes = await ClassesAsync(db, ids, ct);
        var schedules = (await SchedulesAsync(db, ids, ct)).ToLookup(s => s.ClassId, s => s.Day);
        var sessions = (await SessionsAsync(db, ids, ConductionRules.WeekOf(window.Start).Monday, ConductionRules.WeekOf(end).Sunday, ct))
            .ToLookup(s => s.ClassId, s => new MissingConductionRules.Session(s.On, s.Conducted, s.Reason));

        var pending = new Dictionary<int, IReadOnlyList<DateOnly>>();
        foreach (var c in classes)
        {
            var last = c.Last < end ? c.Last.Value : end;
            var missing = MissingConductionRules.MissingDates([.. schedules[c.Id]], window.Start, last, c.First, [.. sessions[c.Id]]);
            if (missing.Count > 0)
            {
                pending[c.Id] = missing;
            }
        }

        return pending;
    }

    private static async Task<List<ClassDays>> ClassesAsync(NpgsqlDataSource db, int[] ids, CancellationToken ct) =>
        await db.ListAsync(
            $"""
            select c.id as "Id", coalesce(c.started_on, (c.created_at at time zone 'UTC')::date) as "First", least(c.shutdown_on, c.completed_on)::text as "Last"
            from classes.classes c
            join platform.v_genders g on g.id = c.gender
            join membership.v_members u on u.token = c.teacher
            where c.status = 'A' and c.id = any({ids})
            limit {MaxClasses}
            """,
            r => new ClassDays(r.Int("Id"), r.Date("First"), r.DateOrNull("Last")),
            ct);

    private static async Task<List<ScheduleRow>> SchedulesAsync(NpgsqlDataSource db, int[] ids, CancellationToken ct) =>
        await db.ListAsync(
            $"""
            select distinct class_id as "ClassId", day as "Day" from classes.class_schedules
            where class_id = any({ids}) and deleted_at is null and day is not null
            limit {MaxSchedules}
            """,
            r => new ScheduleRow(r.Int("ClassId"), r.Int("Day")),
            ct);

    private static async Task<List<SessionRow>> SessionsAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.ListAsync(
            $"""
            select class_id as "ClassId", conducted_on as "On", conducted <> 0 as "Conducted", non_conduction_reason::text as "Reason"
            from classes.class_sessions
            where class_id = any({ids}) and conducted_on >= {from} and conducted_on <= {to} and deleted_at is null
            order by id
            limit {MaxSessions}
            """,
            r => new SessionRow(r.Int("ClassId"), r.Date("On"), r.Bool("Conducted"), r.TextOrNull("Reason")),
            ct);
}
