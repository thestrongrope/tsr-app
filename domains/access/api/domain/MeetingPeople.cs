using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>Somebody the team or group invites today, with the coordinators they stand in for.</summary>
internal sealed record Expected(int Token, int[] StandsInFor);

/// <summary>What is written about one person on one meeting, or, for a planned meeting, what will be.</summary>
internal sealed record PersonRow(int Token, string Invited, string? Mark, int[] StandsInFor);

/// <summary>
/// The people of meetings (issue 200). Who the team or group invites is worked out at each read and written down when a meeting is recorded or cancelled.
/// A member number is written only after that member's lock (class 6001, lowest number first) and a second look, so that no row is left about an account being deleted.
/// </summary>
internal static class MeetingPeople
{
    public const string ByTeam = "by_team";
    public const string Uninvited = "uninvited";

    /// <summary>A team's present members, or a group's present people: its lead, the coordinators of its teams and their stand-ins.</summary>
    public static async Task<IReadOnlyList<Expected>> ComputedAsync(DbTx tx, int? teamId, int? groupId, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            with held as (
              select t.id as team_id from access.teams t where t.id = {teamId} and t.closed_at is null
              union all
              select gt.team_id from access.team_group_teams gt
              join access.teams t on t.id = gt.team_id and t.closed_at is null
              join access.team_groups g on g.id = gt.group_id and g.closed_at is null
              where gt.group_id = {groupId} and gt.ended_at is null),
            p as (
              select m.token, null::int as for_token from held h
              join access.team_members m on m.team_id = h.team_id and m.ended_at is null and ({groupId}::int is null or m.position = 'coordinator')
              union all
              select s.token, s.coordinator_token from held h join access.team_stand_ins s on s.team_id = h.team_id and s.ended_at is null
              union all
              select g.lead_token, null::int from access.team_groups g where g.id = {groupId} and g.closed_at is null and g.lead_token is not null)
            select p.token as "Token", coalesce(array_agg(distinct p.for_token order by p.for_token) filter (where p.for_token is not null), array[]::int[]) as "For"
            from p
            group by p.token
            order by p.token
            """,
            row => new Expected(row.Int("Token"), row.IntArray("For")),
            ct);

    /// <summary>The members' locks, lowest number first: the order every write that locks several takes them in.</summary>
    public static async Task LockAsync(DbTx tx, IEnumerable<int> tokens, CancellationToken ct)
    {
        foreach (var token in tokens.Where(t => t > 0).Distinct().Order())
        {
            await MemberLock.TakeAsync(tx, token, ct);
        }
    }

    /// <summary>
    /// <see cref="ComputedAsync"/> with everybody in it, and <paramref name="also"/>, locked. It looks again under the locks and answers only locked numbers,
    /// so that a deletion that has just completed is not written back.
    /// </summary>
    public static async Task<IReadOnlyList<Expected>> LockedAsync(DbTx tx, int? teamId, int? groupId, IReadOnlyList<int> also, CancellationToken ct)
    {
        var before = await ComputedAsync(tx, teamId, groupId, ct);
        var locked = before.Select(p => p.Token).Concat(before.SelectMany(p => p.StandsInFor)).Concat(also).ToHashSet();
        await LockAsync(tx, locked, ct);
        var after = await ComputedAsync(tx, teamId, groupId, ct);
        return [.. after.Where(p => locked.Contains(p.Token)).Select(p => p with { StandsInFor = [.. p.StandsInFor.Where(locked.Contains)] })];
    }

    public static async Task<IReadOnlyList<PersonRow>> RowsAsync(DbTx tx, int meetingId, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            select token as "Token", invited::text as "Invited", mark::text as "Mark", stands_in_for as "For"
            from access.meeting_people where meeting_id = {meetingId} order by token
            """,
            row => new PersonRow(row.Int("Token"), row.Text("Invited"), row.TextOrNull("Mark"), row.IntArray("For")),
            ct);

    /// <summary>
    /// Those invited: for a planned meeting, who the team or group invites today without those taken off, and those added by hand; for one held or cancelled, what was written down.
    /// </summary>
    public static IReadOnlyList<PersonRow> Invited(string status, IReadOnlyList<Expected> expected, IReadOnlyList<PersonRow> rows)
    {
        var written = rows.Where(r => r.Invited != MeetingRights.TakenOff).ToList();
        if (status != MeetingRights.Planned)
        {
            return written;
        }

        var byToken = rows.ToDictionary(r => r.Token);
        var standsFor = expected.ToDictionary(p => p.Token, p => p.StandsInFor);
        var fromTeam = expected.Where(p => !byToken.ContainsKey(p.Token)).Select(p => new PersonRow(p.Token, ByTeam, null, p.StandsInFor));
        var byHand = written.Select(r => r with { StandsInFor = standsFor.GetValueOrDefault(r.Token, []) });
        return [.. fromTeam.Concat(byHand)];
    }

    /// <summary>Writes down who the team or group invites, on each of these meetings; somebody added by hand or taken off stays as they are. The caller locked them.</summary>
    public static async Task WriteDownAsync(DbTx tx, int[] meetingIds, IReadOnlyList<Expected> expected, CancellationToken ct)
    {
        foreach (var person in expected)
        {
            await tx.ExecuteAsync(
                $"""
                insert into access.meeting_people (meeting_id, token, invited, stands_in_for)
                select id, {person.Token}, 'by_team', {person.StandsInFor} from unnest({meetingIds}) as id
                on conflict (meeting_id, token) do update set stands_in_for = excluded.stands_in_for where access.meeting_people.invited = 'by_hand'
                """,
                ct);
        }
    }
}
