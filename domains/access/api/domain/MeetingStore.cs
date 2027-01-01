using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>A meeting as read for one caller, with what is known of them on it.</summary>
internal sealed record MeetingRow(
    int Id, int? TeamId, int? GroupId, string? TeamName, string? GroupName, string? Series, DateTimeOffset StartsAt, string Timezone, int Length,
    string? Place, string? Link, string? Agenda, int? LedBy, string Status, string? CancelReason, string? Minutes, MeetingFacts Facts);

/// <summary>A meeting and what this caller may do with it.</summary>
internal sealed record SeenMeeting(MeetingRow Row, MeetingRight Right);

/// <summary>
/// Reading, locking and cancelling meetings (issue 200). What a caller may do is decided by <see cref="MeetingRights"/> from facts read in the caller's own transaction.
/// A write takes the team's row or the groups' lock first, then the members' locks (<see cref="MeetingPeople"/>), then writes: the order of the team writes, closing and account deletion.
/// </summary>
internal static class MeetingStore
{
    public const string NotFound = "Meeting not found";
    public const string Taken = "There is already a meeting at that time.";
    public const string Held = "held";
    public const string Cancelled = "cancelled";
    private const string Recorded = "This meeting has been recorded.";
    private const string IsCancelled = "This meeting is cancelled.";
    private const string NotTeamRunner = "Only a coordinator or data administrator of the team can do that.";
    private const string NotLead = "Only the group's lead can do that.";
    private const string NotLeader = "Only the group's lead or the person leading this meeting can do that.";
    private const int MaxRows = 1000;

    /// <summary>The meeting <paramref name="id"/>, or those starting in [<paramref name="from"/>, <paramref name="to"/>) that the caller may have a part in, by start. Agenda and minutes are read for one meeting only.</summary>
    public static async Task<IReadOnlyList<SeenMeeting>> LoadAsync(DbTx tx, int token, int? id, DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select * from (
              select m.id as "Id", m.team_id as "TeamId", m.group_id as "GroupId", t.name::text as "TeamName", g.name::text as "GroupName", m.series::text as "Series",
                     m.starts_at as "StartsAt", m.timezone::text as "Timezone", m.length_minutes as "Length", m.place::text as "Place", m.link::text as "Link",
                     case when {id}::int is not null then m.agenda end::text as "Agenda", m.led_by as "LedBy", m.status::text as "Status", m.cancel_reason::text as "CancelReason", case when {id}::int is not null then m.minutes end::text as "Minutes",
                     (select tm.position::text from access.team_members tm where tm.team_id = t.id and t.closed_at is null and tm.token = {token} and tm.ended_at is null) as "Position",
                     coalesce(g.closed_at is null and (g.lead_token = {token} or exists (
                       select 1 from access.team_group_teams gt
                       join access.teams held on held.id = gt.team_id and held.closed_at is null
                       where gt.group_id = g.id and gt.ended_at is null
                         and (exists (select 1 from access.team_members x where x.team_id = held.id and x.token = {token} and x.ended_at is null and x.position = 'coordinator')
                           or exists (select 1 from access.team_stand_ins s where s.team_id = held.id and s.token = {token} and s.ended_at is null)))), false) as "InGroup",
                     g.id is not null and g.closed_at is null as "GroupOpen",
                     coalesce(g.closed_at is null and g.lead_token = {token}, false) as "LeadsGroup",
                     mp.invited::text as "Invited"
              from access.meetings m
              left join access.teams t on t.id = m.team_id
              left join access.team_groups g on g.id = m.group_id
              left join access.meeting_people mp on mp.meeting_id = m.id and mp.token = {token}
              where ({id}::int is null or m.id = {id}) and ({from}::timestamptz is null or m.starts_at >= {from}) and ({to}::timestamptz is null or m.starts_at < {to})
            ) r
            where {id}::int is not null or r."Position" is not null or r."InGroup" or r."Invited" is not null
            order by r."StartsAt", r."Id"
            limit {MaxRows}
            """,
            row => Read(row, token),
            ct);
        return [.. rows.Select(r => new SeenMeeting(r, MeetingRights.Of(r.Facts)))];
    }

    /// <summary>The meeting as the caller may see it, or null: a meeting they have no part in reads as an unknown one.</summary>
    public static async Task<SeenMeeting?> FindAsync(DbTx tx, int token, int id, CancellationToken ct)
    {
        var found = await LoadAsync(tx, token, id, null, null, ct);
        return found.Count == 1 && found[0].Right.Sees ? found[0] : null;
    }

    /// <summary>
    /// For a write: reads the meeting for the caller (404 "Meeting not found"), takes the team's row or the groups' lock, and reads it again under the lock.
    /// The first read keeps somebody with no part in it from queuing on a lock that others need.
    /// </summary>
    public static async Task<Outcome<SeenMeeting>> OpenAsync(DbTx tx, int token, int id, CancellationToken ct)
    {
        if (await FindAsync(tx, token, id, ct) is not { } before)
        {
            return Outcome<SeenMeeting>.Fail(StatusCodes.Status404NotFound, NotFound);
        }

        await LockOwnerAsync(tx, before.Row.TeamId, ct);
        var seen = await FindAsync(tx, token, id, ct);
        return seen is null ? Outcome<SeenMeeting>.Fail(StatusCodes.Status404NotFound, NotFound) : Outcome<SeenMeeting>.Ok(seen);
    }

    /// <summary>The team's row, or for a group the groups' lock: what every write of a meeting holds first.</summary>
    public static async Task LockOwnerAsync(DbTx tx, int? teamId, CancellationToken ct)
    {
        if (teamId is null)
        {
            await GroupStore.LockAsync(tx, ct);
            return;
        }

        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ExecuteAsync($"select 1 from access.teams where id = {teamId} for update", ct);
    }

    /// <summary>403 unless the caller may change the meeting and its people.</summary>
    public static Refusal? RefuseChange(SeenMeeting seen) => seen.Right.Changes ? null : MayNotChange(seen.Row.TeamId);

    public static Refusal MayNotChange(int? teamId) => new(StatusCodes.Status403Forbidden, teamId is null ? NotLead : NotTeamRunner);

    /// <summary>403 unless the caller may record or cancel the meeting.</summary>
    public static Refusal? RefuseRecord(SeenMeeting seen) =>
        seen.Right.Records ? null : new Refusal(StatusCodes.Status403Forbidden, seen.Row.TeamId is null ? NotLeader : NotTeamRunner);

    /// <summary>409 unless the meeting is still planned.</summary>
    public static Refusal? RefuseNotPlanned(string status) => status switch
    {
        Held => new Refusal(StatusCodes.Status409Conflict, Recorded),
        Cancelled => new Refusal(StatusCodes.Status409Conflict, IsCancelled),
        _ => null,
    };

    /// <summary>409 for a cancelled meeting, which cannot be recorded.</summary>
    public static Refusal? RefuseCancelled(string status) => status == Cancelled ? new Refusal(StatusCodes.Status409Conflict, IsCancelled) : null;

    /// <summary>One row of a meeting's record of changes. A member number is only ever in <paramref name="change"/>'s token, so that an account deletion finds it.</summary>
    public static Task RecordAsync(DbTx tx, TimeProvider clock, MeetingFact change, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"""
            insert into access.meeting_changes (meeting_id, token, change, old_value, new_value, changed_by, changed_at)
            values ({change.MeetingId}, {change.Token}, {change.Change}, {change.OldValue}, {change.NewValue}, {change.By}, {clock.GetUtcNow()})
            """,
            ct);

    /// <summary>The planned meetings of this series from <paramref name="from"/> on, earliest first; a single meeting is itself.</summary>
    public static async Task<int[]> FollowingAsync(DbTx tx, MeetingRow meeting, CancellationToken ct) =>
        meeting.Series is { } series
            ? [.. await tx.ListAsync(
                $"""select id as "Id" from access.meetings where series = {series}::uuid and status = 'planned' and starts_at >= {meeting.StartsAt} order by starts_at""",
                row => row.Int("Id"),
                ct)]
            : [meeting.Id];

    /// <summary>Cancels the coming meetings of a team or a group that is being closed (TEAM R58), before its members are ended. The caller holds the owner's lock.</summary>
    public static async Task CancelComingAsync(DbTx tx, TimeProvider clock, int? teamId, int? groupId, string reason, int by, CancellationToken ct)
    {
        var coming = await tx.ListAsync(
            $"""
            select id as "Id" from access.meetings
            where (team_id = {teamId} or group_id = {groupId}) and status = 'planned' and starts_at > {clock.GetUtcNow()}
            order by starts_at
            """,
            row => row.Int("Id"),
            ct);
        await CancelAsync(tx, clock, [.. coming], teamId, groupId, reason, by, ct);
    }

    /// <summary>Cancels planned meetings of one team or group: who was invited is written down first and no longer changes.</summary>
    public static async Task CancelAsync(DbTx tx, TimeProvider clock, int[] meetingIds, int? teamId, int? groupId, string reason, int by, CancellationToken ct)
    {
        if (meetingIds.Length == 0)
        {
            return;
        }

        var people = await MeetingPeople.LockedAsync(tx, teamId, groupId, [], ct);
        await MeetingPeople.WriteDownAsync(tx, meetingIds, people, ct);
        await tx.ExecuteAsync($"update access.meetings set status = 'cancelled', cancel_reason = {reason} where id = any({meetingIds})", ct);
        foreach (var id in meetingIds)
        {
            await RecordAsync(tx, clock, new MeetingFact(id, "cancelled", by, NewValue: reason), ct);
        }
    }

    private static MeetingRow Read(DbRow row, int token)
    {
        var teamId = row.IntOrNull("TeamId");
        var status = row.Text("Status");
        var ledBy = row.IntOrNull("LedBy");
        var facts = new MeetingFacts(
            status, teamId is not null, row.TextOrNull("Position"), row.Bool("GroupOpen"), row.Bool("InGroup"), row.Bool("LeadsGroup"), ledBy == token, row.TextOrNull("Invited"));
        return new MeetingRow(
            row.Int("Id"), teamId, row.IntOrNull("GroupId"), row.TextOrNull("TeamName"), row.TextOrNull("GroupName"), row.TextOrNull("Series"),
            row.Instant("StartsAt"), row.Text("Timezone"), row.Int("Length"), row.TextOrNull("Place"), row.TextOrNull("Link"), row.TextOrNull("Agenda"), ledBy,
            status, row.TextOrNull("CancelReason"), row.TextOrNull("Minutes"), facts);
    }
}

/// <summary>One changed fact of a meeting: what changed, by which user, about which member (null for the meeting itself), and the old and new text.</summary>
internal sealed record MeetingFact(int MeetingId, string Change, int By, int? Token = null, string? OldValue = null, string? NewValue = null);
