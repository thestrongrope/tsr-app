using System.Text.RegularExpressions;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// Forms filled late: more than <see cref="LateAfterDays"/> days after the class's date, counted in days of the class's time zone (that of its oldest live schedule slot; none, or a name this host does not know, is UTC).
/// Filled is the form's <c>created_at</c>: edits do not move it, deleted records do not count, and two records of one date count once, by the earliest. A class not held has a form too.
/// </summary>
internal static partial class LateForms
{
    internal const int LateAfterDays = 3;
    private const int MostRows = 200000;
    private const int MostClasses = 20000;

    internal sealed record Filed(int ClassId, DateOnly On, DateTimeOffset At);

    internal sealed record LateForm(int ClassId, DateOnly On, DateOnly Filled, int Days);

    private sealed record ZoneRow(int ClassId, string? Zone);

    // As notifications' WallClock: an IANA-looking name only, converted here so that a bad one cannot fail the whole report in SQL.
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_+-]*(/[A-Za-z0-9_+-]+){0,2}\z")]
    private static partial Regex ZoneName();

    /// <summary>The form as a late one, or null when it was filled in time.</summary>
    internal static LateForm? Of(Filed filed, string? zoneName)
    {
        var name = zoneName?.Trim() ?? string.Empty;
        var zone = name.Length <= 64 && ZoneName().IsMatch(name) && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var found) ? found : TimeZoneInfo.Utc;
        var filled = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(filed.At, zone).DateTime);
        var days = filled.DayNumber - filed.On.DayNumber;
        return days > LateAfterDays ? new LateForm(filed.ClassId, filed.On, filled, days) : null;
    }

    /// <summary>The late forms of the classes for the class dates from <paramref name="from"/> to <paramref name="to"/>, by class and date. <c>Complete</c> is false when the read stopped at its row cap. Two queries.</summary>
    public static async Task<(IReadOnlyList<LateForm> Forms, bool Complete)> LoadAsync(NpgsqlDataSource db, int[] ids, DateOnly from, DateOnly to, CancellationToken ct)
    {
        // The HAVING clause only drops what cannot be late in any zone: the local day is at most 14 hours ahead of UTC.
        var filed = await db.ListAsync(
            $"""
            select class_id as "ClassId", conducted_on as "On", min(created_at) as "At"
            from classes.class_sessions
            where class_id = any({ids}) and deleted_at is null and conducted_on >= {from} and conducted_on <= {to}
            group by class_id, conducted_on
            having min(created_at) >= (conducted_on + {LateAfterDays})::timestamp at time zone 'UTC'
            order by class_id, conducted_on
            limit {MostRows}
            """,
            r => new Filed(r.Int("ClassId"), r.Date("On"), r.Instant("At")),
            ct);
        var candidates = filed.Select(f => f.ClassId).Distinct().ToArray();
        var zones = (await db.ListAsync(
            $"""
            select distinct on (class_id) class_id as "ClassId", timezone::text as "Zone"
            from classes.class_schedules
            where class_id = any({candidates}) and deleted_at is null
            order by class_id, id
            limit {MostClasses}
            """,
            r => new ZoneRow(r.Int("ClassId"), r.TextOrNull("Zone")),
            ct)).ToDictionary(z => z.ClassId, z => z.Zone);
        List<LateForm> late = [.. filed.Select(f => Of(f, zones.GetValueOrDefault(f.ClassId))).OfType<LateForm>()];
        return (late, filed.Count < MostRows);
    }
}
