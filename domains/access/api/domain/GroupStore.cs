using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>A group as a write sees it, its row locked.</summary>
internal sealed record LockedGroup(int Id, string Name, int Gender, string? Rhythm);

/// <summary>One changed fact of a group: the team or the member it is about (null for the group itself), by which user.</summary>
internal sealed record GroupFact(int GroupId, string Change, int By, int? TeamId = null, int? Token = null);

/// <summary>The event access.team_group_changed. It names no member: an account deletion erases the change rows, and the outbox keeps its events.</summary>
internal sealed record TeamGroupChanged(int GroupId, string Change, int By);

/// <summary>
/// Reading and locking groups, and the record of a change. A group's people are not stored: each read takes the present coordinators of its present teams, their stand-ins and its lead.
/// Group writes are serialised by <see cref="GroupStore.LockAsync"/>, not by row locks: a group's row is locked only as it is written, after any member's lock, so that an account deletion cannot deadlock with a write.
/// </summary>
internal static class GroupStore
{
    private const string NotFound = "Group not found";
    private const string Closed = "This group is closed";
    private const string BadTeams = "Choose present teams on the same side.";
    private const int LockClass = 6002;
    private const int MaxGroups = 1000;
    private const int MaxRows = 10000;

    /// <summary>
    /// The groups' lock: taken before any row by every group write, by closing a team and by changing a team's side, so that a team cannot be closed or change side while it is
    /// being put in a group, and no two of these can wait for each other.
    /// </summary>
    public static async Task LockAsync(DbTx tx, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ExecuteAsync($"select pg_advisory_xact_lock({LockClass}, 0)", ct);
    }

    /// <summary>Reads the group, 404 when it is unknown or outside the reach (the same answer), then 409 when it is closed. The caller holds <see cref="LockAsync"/>.</summary>
    public static async Task<Outcome<LockedGroup>> OpenAsync(DbTx tx, int groupId, int[] genders, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select g.id as "Id", g.name as "Name", g.gender as "Gender", g.rhythm::text as "Rhythm", g.closed_at is not null as "Closed"
            from access.team_groups g
            where g.id = {groupId} and g.gender = any({genders})
            """,
            row => (Group: new LockedGroup(row.Int("Id"), row.Text("Name"), row.Int("Gender"), row.TextOrNull("Rhythm")), Closed: row.Bool("Closed")),
            ct);
        if (rows.Count == 0)
        {
            return Outcome<LockedGroup>.Fail(StatusCodes.Status404NotFound, NotFound);
        }

        return rows[0].Closed ? Outcome<LockedGroup>.Fail(StatusCodes.Status409Conflict, Closed) : Outcome<LockedGroup>.Ok(rows[0].Group);
    }

    /// <summary>Why these cannot be a group's teams: one is not a present team of the gender (one sentence, so that the other side's teams read as unknown). The caller holds <see cref="LockAsync"/>.</summary>
    public static async Task<Refusal?> RefuseTeamsAsync(DbTx tx, int[] teamIds, int gender, CancellationToken ct)
    {
        var present = await tx.ScalarAsync<long>($"select count(*) from access.teams where id = any({teamIds}) and gender = {gender} and closed_at is null", ct);
        return present == teamIds.Length ? null : new Refusal(StatusCodes.Status422UnprocessableEntity, BadTeams);
    }

    public static async Task AddTeamAsync(DbTx tx, TimeProvider clock, int groupId, int teamId, int operatorId, CancellationToken ct)
    {
        await tx.ExecuteAsync($"insert into access.team_group_teams (group_id, team_id, added_by, added_at) values ({groupId}, {teamId}, {operatorId}, {clock.GetUtcNow()})", ct);
        await RecordAsync(tx, clock, new GroupFact(groupId, "team_added", operatorId, TeamId: teamId), null, null, ct);
    }

    /// <summary>One row of the record and its event, on the caller's transaction: one per changed fact.</summary>
    public static async Task RecordAsync(DbTx tx, TimeProvider clock, GroupFact fact, string? oldValue, string? newValue, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"""
            insert into access.team_group_changes (group_id, team_id, token, change, old_value, new_value, changed_by, changed_at)
            values ({fact.GroupId}, {fact.TeamId}, {fact.Token}, {fact.Change}, {oldValue}, {newValue}, {fact.By}, {clock.GetUtcNow()})
            """,
            ct);
        await Outbox.WriteAsync(tx, "access.team_group_changed", new TeamGroupChanged(fact.GroupId, fact.Change, fact.By), AccessJson.Default.TeamGroupChanged, clock, ct);
    }

    /// <summary>
    /// The present groups of these genders, by gender, name and id: all of them, only <paramref name="groupId"/>, or only those <paramref name="member"/> is among the people of.
    /// Three queries, however many groups.
    /// </summary>
    public static async Task<IReadOnlyList<GroupView>> ViewsAsync(DbTx tx, int[] genders, int? groupId, int? member, CancellationToken ct)
    {
        var groups = await tx.ListAsync(
            $"""
            select g.id as "Id", g.name as "Name", g.gender as "Gender", g.rhythm::text as "Rhythm"
            from access.team_groups g
            where g.closed_at is null and g.gender = any({genders}) and coalesce({groupId}, g.id) = g.id
              and ({member}::int is null
                or g.lead_token = {member}
                or exists (
                  select 1 from access.team_group_teams gt
                  join access.teams t on t.id = gt.team_id and t.closed_at is null
                  where gt.group_id = g.id and gt.ended_at is null
                    and (exists (select 1 from access.team_members m where m.team_id = t.id and m.token = {member} and m.ended_at is null and m.position = 'coordinator')
                      or exists (select 1 from access.team_stand_ins s where s.team_id = t.id and s.token = {member} and s.ended_at is null))))
            order by g.gender, g.name, g.id
            limit {MaxGroups}
            """,
            row => new GroupView(row.Int("Id"), row.Text("Name"), row.Int("Gender"), [], [], row.TextOrNull("Rhythm")),
            ct);
        var ids = groups.Select(g => g.Id).ToArray();
        var teams = await TeamsAsync(tx, ids, ct);
        var people = await PeopleAsync(tx, ids, ct);
        return [.. groups.Select(g => g with { Teams = [.. teams[g.Id]], People = [.. people[g.Id]] })];
    }

    private static async Task<ILookup<int, GroupTeam>> TeamsAsync(DbTx tx, int[] groupIds, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select gt.group_id as "GroupId", t.id as "Id", t.name as "Name"
            from access.team_group_teams gt
            join access.teams t on t.id = gt.team_id and t.closed_at is null
            where gt.group_id = any({groupIds}) and gt.ended_at is null
            order by t.name, t.id
            limit {MaxRows}
            """,
            row => (GroupId: row.Int("GroupId"), Team: new GroupTeam(row.Int("Id"), row.Text("Name"))),
            ct);
        return rows.ToLookup(r => r.GroupId, r => r.Team);
    }

    // The coordinators of the present teams, their stand-ins and the lead, each once per group: the lead first, then by name.
    private static async Task<ILookup<int, GroupPerson>> PeopleAsync(DbTx tx, int[] groupIds, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            with held as (
              select gt.group_id, gt.team_id from access.team_group_teams gt join access.teams t on t.id = gt.team_id and t.closed_at is null
              where gt.group_id = any({groupIds}) and gt.ended_at is null),
            p as (
              select h.group_id, m.token, h.team_id as coordinates, null::int as for_team, null::int as for_token, false as lead
              from held h join access.team_members m on m.team_id = h.team_id and m.ended_at is null and m.position = 'coordinator'
              union all
              select h.group_id, s.token, null::int, h.team_id, s.coordinator_token, false
              from held h join access.team_stand_ins s on s.team_id = h.team_id and s.ended_at is null
              union all
              select id, lead_token, null::int, null::int, null::int, true from access.team_groups where id = any({groupIds}) and lead_token is not null)
            select p.group_id as "GroupId", p.token as "Token", coalesce(n.name, '')::text as "Name", bool_or(p.lead) as "Lead",
                   array_remove(array_agg(p.coordinates order by p.coordinates), null) as "Coordinates",
                   coalesce(array_agg(p.for_team order by p.for_team, p.for_token) filter (where p.for_team is not null), array[]::int[]) as "ForTeams",
                   coalesce(array_agg(p.for_token order by p.for_team, p.for_token) filter (where p.for_team is not null), array[]::int[]) as "ForTokens",
                   coalesce(array_agg(coalesce(f.name, '')::text order by p.for_team, p.for_token) filter (where p.for_team is not null), array[]::text[]) as "ForNames"
            from p
            left join lateral (select v.name from membership.v_members v where v.token = p.token order by v.user_id limit 1) n on true
            left join lateral (select v.name from membership.v_members v where v.token = p.for_token order by v.user_id limit 1) f on true
            group by p.group_id, p.token, n.name
            order by bool_or(p.lead) desc, lower(coalesce(n.name, '')::text), p.token
            limit {MaxRows}
            """,
            row =>
            {
                var teams = row.IntArray("ForTeams");
                var tokens = row.IntArray("ForTokens");
                var names = row.TextArray("ForNames");
                StandsIn[] standsIn = [.. teams.Select((team, i) => new StandsIn(team, PhpText.HtmlDecode(names[i]), tokens[i]))];
                return (GroupId: row.Int("GroupId"), Person: new GroupPerson(row.Int("Token"), PhpText.HtmlDecode(row.Text("Name")), row.Bool("Lead"), row.IntArray("Coordinates"), standsIn));
            },
            ct);
        return rows.ToLookup(r => r.GroupId, r => r.Person);
    }

    /// <summary>Commits the write and answers the group as the list shows it, read inside the same transaction.</summary>
    public static async Task<IResult> CommitAsync(DbTx tx, int groupId, int[] genders, CancellationToken ct)
    {
        var view = (await ViewsAsync(tx, genders, groupId, null, ct))[0];
        await tx.CommitAsync(ct);
        return Results.Json(new GroupAnswer(view), AccessJson.Answers.GroupAnswer);
    }
}
