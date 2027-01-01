using System.Globalization;
using System.Text.Json;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api;

/// <summary>
/// The published read of the meetings report (issue 200, TEAM R29 to R31, R83): how often each team and group should meet, which are overdue, and who came. The routes of the app and the tool of a
/// connected AI app both answer from here, so they cannot differ. A holder of teams:manage reads the sides they reach; a team's coordinator and a group's lead their own one only.
/// No answer holds minutes, agenda, place or link.
/// </summary>
public static class MeetingReports
{
    private const int MaxOwners = 2000;
    private const int MaxMeetings = 1000;
    private const int MaxMarks = 50000;
    private const int MonthsBack = 12;

    /// <summary>May the caller read the report of every team and group of a side: they hold teams:manage.</summary>
    public static async Task<bool> MayAsync(Permissions permissions, Caller caller, CancellationToken ct) => (await ReachAsync(permissions, caller, ct)).Length > 0;

    /// <summary>
    /// The report of the caller's sides as JSON, narrowed to one <paramref name="gender"/> and to one <paramref name="state"/> (overdue, on_time, waiting, not_set) when given;
    /// null when the caller reaches no side.
    /// </summary>
    public static async Task<(string Json, int Rows)?> ReportAsync(
        NpgsqlDataSource source, Permissions permissions, TimeProvider clock, Caller caller, int? gender, string? state, CancellationToken ct)
    {
        var genders = await ReachAsync(permissions, caller, ct);
        if (genders.Length == 0)
        {
            return null;
        }

        int[] asked = gender is int one ? [.. genders.Where(g => g == one)] : genders;
        var report = await ListAsync(source, clock, asked, ct);
        var kept = report.Entries.Where(e => state is null || (state == "waiting" ? e.Waiting > 0 : e.State == state)).ToList();
        return (JsonSerializer.Serialize(report with { Entries = kept }, AccessJson.Answers.MeetingReportAnswer), kept.Count);
    }

    /// <summary>One team's or group's report as JSON; null when there is no such open one that the caller may read.</summary>
    public static async Task<(string Json, int Rows)?> ReportOfAsync(
        NpgsqlDataSource source, Permissions permissions, TimeProvider clock, Caller caller, bool isGroup, int id, CancellationToken ct)
    {
        var report = await OneAsync(source, permissions, clock, caller, isGroup, id, ct);
        return report is null ? null : (JsonSerializer.Serialize(report, AccessJson.Answers.MeetingReportOfAnswer), report.Meetings.Count);
    }

    internal static async Task<MeetingReportAnswer> ListAsync(NpgsqlDataSource source, TimeProvider clock, int[] genders, CancellationToken ct)
    {
        await using var read = await source.BeginAsync(ct);
        var owners = await OwnersAsync(read, clock.GetUtcNow(), null, null, 0, ct);
        return new MeetingReportAnswer(genders, MeetingReport.Ordered(owners.Where(o => genders.Contains(o.Entry.Gender)).Select(o => o.Entry)));
    }

    internal static async Task<MeetingReportOfAnswer?> OneAsync(
        NpgsqlDataSource source, Permissions permissions, TimeProvider clock, Caller caller, bool isGroup, int id, CancellationToken ct)
    {
        // Before the transaction: the permissions are read on a connection of their own.
        var genders = await ReachAsync(permissions, caller, ct);
        var now = clock.GetUtcNow();
        int? teamId = isGroup ? null : id;
        int? groupId = isGroup ? id : null;
        await using var read = await source.BeginAsync(ct);
        var found = await OwnersAsync(read, now, teamId, groupId, caller.Token, ct);
        if (found.Count == 0 || (!genders.Contains(found[0].Entry.Gender) && !found[0].Runs))
        {
            return null;
        }

        var marks = await MarksAsync(read, now, teamId, groupId, ct);
        var names = await MeetingViews.NamesAsync(read, [.. marks.Select(m => m.Token).Distinct()], ct);
        return new MeetingReportOfAnswer(found[0].Entry, await MeetingsAsync(read, now, teamId, groupId, Attendees(marks, names), ct), Shares(marks, names));
    }

    private static async Task<int[]> ReachAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(caller);
        return TeamRules.GendersOf(await permissions.ScopesOfAsync(caller, TeamRules.Manage, ct));
    }

    // The open teams and groups, or one of them, each with what is beside it in the report and whether the caller coordinates or leads it.
    // A meeting is waiting once it has ended, planned; the next one is a planned one that has not.
    // Each reads only its own meetings, by its index: teams and groups apart, because an "or" of the two walks the meetings of all of them.
    private static async Task<IReadOnlyList<(ReportEntry Entry, bool Runs)>> OwnersAsync(
        DbTx tx, DateTimeOffset now, int? teamId, int? groupId, int token, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            with owners as (
              select 'team' as kind, t.id, t.name::text as name, t.gender, t.rhythm::text as rhythm, t.rhythm_set_at, t.id as team_id, null::int as group_id,
                     exists (select 1 from access.team_members x where x.team_id = t.id and x.token = {token} and x.ended_at is null and x.position = 'coordinator') as runs
              from access.teams t where t.closed_at is null
              union all
              select 'group', g.id, g.name::text, g.gender, g.rhythm::text, g.rhythm_set_at, null::int, g.id, coalesce(g.lead_token = {token}, false)
              from access.team_groups g where g.closed_at is null)
            select o.kind as "Kind", o.id as "Id", o.name as "Name", o.gender as "Gender", o.rhythm as "Rhythm", o.rhythm_set_at as "SetAt", o.runs and {token} > 0 as "Runs",
                   m.held_at as "HeldAt", m.held_zone as "HeldZone", m.next_at as "NextAt", m.next_zone as "NextZone", m.waiting as "Waiting", m.reason as "Reason"
            from owners o
            cross join lateral (
              select max(x.starts_at) filter (where x.status = 'held') as held_at,
                     (array_agg(x.timezone::text order by x.starts_at desc) filter (where x.status = 'held'))[1] as held_zone,
                     min(x.starts_at) filter (where x.status = 'planned' and x.ends_at > {now}) as next_at,
                     (array_agg(x.timezone::text order by x.starts_at) filter (where x.status = 'planned' and x.ends_at > {now}))[1] as next_zone,
                     (count(*) filter (where x.status = 'planned' and x.ends_at <= {now}))::int as waiting,
                     (array_agg(case when x.status = 'cancelled' then x.cancel_reason::text end order by x.starts_at desc, x.id desc) filter (where x.starts_at <= {now}))[1] as reason
              from (select m.*, m.starts_at + make_interval(mins => m.length_minutes) as ends_at from access.meetings m where m.team_id = o.team_id
                    union all
                    select m.*, m.starts_at + make_interval(mins => m.length_minutes) from access.meetings m where m.group_id = o.group_id) x) m
            where (({teamId}::int is null and {groupId}::int is null) or o.team_id = {teamId} or o.group_id = {groupId})
            order by o.kind, o.id
            limit {MaxOwners}
            """,
            row => (Entry: EntryOf(row, now), Runs: row.Bool("Runs")),
            ct);

    private static ReportEntry EntryOf(DbRow row, DateTimeOffset now)
    {
        // Every column is read on every row, whether or not there is such a meeting (DbRow).
        var (heldAt, heldZone, nextAt, nextZone) = (row.InstantOrNull("HeldAt"), row.TextOrNull("HeldZone"), row.InstantOrNull("NextAt"), row.TextOrNull("NextZone"));
        var held = heldAt is DateTimeOffset at ? new HeldMeeting(at, heldZone!) : null;
        var next = nextAt is DateTimeOffset coming ? DayOf(coming, nextZone!) : null;
        var rhythm = row.TextOrNull("Rhythm");
        var state = MeetingReport.StateOf(rhythm, row.InstantOrNull("SetAt"), held, now);
        return new ReportEntry(
            row.Text("Kind"), row.Int("Id"), row.Text("Name"), row.Int("Gender"), rhythm, state.State, state.Days,
            held is null ? null : DayOf(held.StartsAt, held.Timezone), next, row.Int("Waiting"), row.TextOrNull("Reason"));
    }

    // The past meetings of the last 12 months, newest first; one still running is none of the three.
    private static async Task<IReadOnlyList<ReportMeeting>> MeetingsAsync(
        DbTx tx, DateTimeOffset now, int? teamId, int? groupId, ILookup<int, ReportAttendee> attendees, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            select m.id as "Id", m.starts_at as "StartsAt", m.timezone::text as "Timezone", m.status::text as "Status", case when m.status = 'cancelled' then m.cancel_reason::text end as "Reason"
            from access.meetings m
            where (m.team_id = {teamId} or m.group_id = {groupId}) and m.starts_at >= {now.AddMonths(-MonthsBack)} and m.starts_at <= {now}
              and (m.status <> 'planned' or m.starts_at + make_interval(mins => m.length_minutes) <= {now})
            order by m.starts_at desc, m.id desc
            limit {MaxMeetings}
            """,
            row =>
            {
                var id = row.Int("Id");
                var zone = row.Text("Timezone");
                var local = MeetingViews.LocalOf(row.Instant("StartsAt"), zone);
                var status = row.Text("Status");
                var reason = row.TextOrNull("Reason");
                return new ReportMeeting(
                    local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), local.ToString("HH:mm", CultureInfo.InvariantCulture), zone,
                    status == MeetingRights.Planned ? "waiting" : status, reason, status == MeetingStore.Held ? [.. attendees[id]] : null);
            },
            ct);

    // What the held meetings of the last 12 months wrote down about each person: read once, for the shares and for who came to each.
    private static async Task<IReadOnlyList<Mark>> MarksAsync(DbTx tx, DateTimeOffset now, int? teamId, int? groupId, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            select p.meeting_id as "MeetingId", p.token as "Token", p.invited::text as "Invited", p.mark::text as "Mark", p.stands_in_for as "For"
            from access.meeting_people p
            join access.meetings m on m.id = p.meeting_id
            where (m.team_id = {teamId} or m.group_id = {groupId}) and m.status = 'held' and m.starts_at >= {now.AddMonths(-MonthsBack)}
            order by p.meeting_id, p.token
            limit {MaxMarks}
            """,
            row => new Mark(row.Int("MeetingId"), row.Int("Token"), row.Text("Invited"), row.TextOrNull("Mark"), row.IntArray("For")),
            ct);

    // By name, then number, as on a meeting's own screen. Names only: a member number leaves the server only to those who may record a meeting (MEET-Q1).
    private static ILookup<int, ReportAttendee> Attendees(IReadOnlyList<Mark> marks, IReadOnlyDictionary<int, string> names) =>
        MeetingReport.Attendance(marks)
            .OrderBy(c => names.GetValueOrDefault(c.Token, string.Empty), StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.Token)
            .ToLookup(c => c.MeetingId, c => new ReportAttendee(names.GetValueOrDefault(c.Token, string.Empty), c.Value, c.Represented, c.Uninvited));

    private static IReadOnlyList<ReportShare> Shares(IReadOnlyList<Mark> marks, IReadOnlyDictionary<int, string> names) =>
    [
        .. MeetingReport.Shares(marks)
            .OrderBy(s => names.GetValueOrDefault(s.Key, string.Empty), StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.Key)
            .Select(s => new ReportShare(names.GetValueOrDefault(s.Key, string.Empty), s.Value.Present, s.Value.Of, s.Value.Represented, s.Value.NotMarked)),
    ];

    private static string DayOf(DateTimeOffset at, string timezone) => MeetingViews.LocalOf(at, timezone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
