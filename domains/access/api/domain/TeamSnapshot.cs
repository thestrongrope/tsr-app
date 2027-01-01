using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The teams and groups the changes can reach: what is locked first and what is compared before and after.</summary>
internal sealed class TeamScope(HashSet<int> teams, HashSet<int> groups)
{
    public HashSet<int> Teams { get; } = teams;

    public HashSet<int> Groups { get; } = groups;
}

/// <summary>A coming meeting, and whose it is.</summary>
internal sealed record ComingMeeting(int Id, int? TeamId, int? GroupId, DateTimeOffset StartsAt, string Timezone);

/// <summary>The teams, groups and coming meetings in reach, at one moment inside the transaction.</summary>
internal sealed record TeamSnapshot(Dictionary<int, TeamView> Teams, Dictionary<int, GroupView> Groups, List<ComingMeeting> Meetings)
{
    /// <summary>
    /// Every lock of the changes, before any write and in the order the screens use: the groups' lock when one of them needs it, then the teams' rows by id, then the members by number.
    /// The members reached by closing a team or a group, and by a change of lead, are among them.
    /// </summary>
    public static async Task<TeamScope> LockAsync(DbTx tx, IReadOnlyList<TeamStep> steps, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        if (steps.Any(s => s.GroupsLock))
        {
            await GroupStore.LockAsync(tx, ct);
        }

        int[] named = [.. steps.Select(s => s.Group).OfType<int>().Distinct()];
        var asked = steps.SelectMany(s => s.Teams).ToHashSet();
        var held = await tx.ListAsync(
            $"""select team_id as "TeamId" from access.team_group_teams where group_id = any({named}) and ended_at is null""",
            row => row.Int("TeamId"),
            ct);
        int[] teams = [.. asked.Union(held).Order()];
        await tx.ListAsync($"""select id as "Id" from access.teams where id = any({teams}) order by id for update""", row => row.Int("Id"), ct);
        await MeetingPeople.LockAsync(tx, await ReachedAsync(tx, steps, ct), ct);

        // A change to a team is seen in the groups that hold it.
        int[] changed = [.. asked];
        var holding = await tx.ListAsync(
            $"""select distinct group_id as "GroupId" from access.team_group_teams where team_id = any({changed}) and ended_at is null""",
            row => row.Int("GroupId"),
            ct);
        return new TeamScope([.. teams], [.. named, .. holding]);
    }

    private static async Task<IReadOnlyList<int>> ReachedAsync(DbTx tx, IReadOnlyList<TeamStep> steps, CancellationToken ct)
    {
        var members = steps.SelectMany(s => s.Members).ToHashSet();
        foreach (var step in steps)
        {
            if (step.ClosedTeam is not null || step.ClosesGroup)
            {
                var people = await MeetingPeople.ComputedAsync(tx, step.ClosedTeam, step.ClosesGroup ? step.Group : null, ct);
                members.UnionWith(people.Select(p => p.Token));
                members.UnionWith(people.SelectMany(p => p.StandsInFor));
            }

            if (step.ChangesLead)
            {
                members.UnionWith(await tx.ListAsync(
                    $"""select lead_token as "Lead" from access.team_groups where id = {step.Group} and lead_token is not null""",
                    row => row.Int("Lead"),
                    ct));
            }
        }

        return [.. members];
    }

    /// <summary>The teams and groups in reach, and the coming meetings of those the steps close: nothing else cancels a meeting.</summary>
    public static async Task<TeamSnapshot> ReadAsync(
        DbTx tx, TimeProvider clock, int[] genders, TeamScope scope, IReadOnlyList<TeamStep> steps, CancellationToken ct)
    {
        var teams = (await TeamStore.ViewsAsync(tx, genders, null, ct)).Where(t => scope.Teams.Contains(t.Id)).ToDictionary(t => t.Id);
        var groups = (await GroupStore.ViewsAsync(tx, genders, null, null, ct)).Where(g => scope.Groups.Contains(g.Id)).ToDictionary(g => g.Id);
        int[] closedTeams = [.. steps.Select(s => s.ClosedTeam).OfType<int>()];
        int[] closedGroups = [.. steps.Where(s => s.ClosesGroup).Select(s => s.Group).OfType<int>()];
        return new TeamSnapshot(teams, groups, await MeetingsAsync(tx, clock, closedTeams, closedGroups, ct));
    }

    /// <summary>
    /// This snapshot after one step, reading again only what the step can have changed: its teams, its group and the groups that held one of those teams.
    /// So a list of changes reads everything once, however long it is.
    /// </summary>
    public async Task<TeamSnapshot> AfterAsync(
        DbTx tx, TimeProvider clock, int[] genders, TeamStep step, int? newTeam, int? newGroup, CancellationToken ct)
    {
        // A change of a group alters no team: its team_ids say who it holds, so no team is read again for it.
        HashSet<int> teamIds = step.Group is null && newGroup is null ? [.. step.Teams] : [];
        if (newTeam is int openedTeam)
        {
            teamIds.Add(openedTeam);
        }

        HashSet<int> groupIds = [.. Groups.Values.Where(g => g.Teams.Any(t => teamIds.Contains(t.Id))).Select(g => g.Id)];
        foreach (var named in new[] { step.Group, newGroup }.OfType<int>())
        {
            groupIds.Add(named);
        }

        var teams = new Dictionary<int, TeamView>(Teams);
        foreach (var id in teamIds)
        {
            teams.Remove(id);
            foreach (var team in await TeamStore.ViewsAsync(tx, genders, id, ct))
            {
                teams.Add(id, team);
            }
        }

        var groups = new Dictionary<int, GroupView>(Groups);
        foreach (var id in groupIds)
        {
            groups.Remove(id);
            foreach (var group in await GroupStore.ViewsAsync(tx, genders, id, null, ct))
            {
                groups.Add(id, group);
            }
        }

        var meetings = Meetings;
        int? closedGroup = step.ClosesGroup ? step.Group : null;
        if (step.ClosedTeam is not null || closedGroup is not null)
        {
            int[] closedTeams = step.ClosedTeam is int team ? [team] : [];
            int[] closedGroups = closedGroup is int group ? [group] : [];
            var left = await MeetingsAsync(tx, clock, closedTeams, closedGroups, ct);
            meetings = [.. Meetings.Where(m => m.TeamId != (step.ClosedTeam ?? -1) && m.GroupId != (closedGroup ?? -1)), .. left];
        }

        return new TeamSnapshot(teams, groups, meetings);
    }

    // No limit: every meeting that would be cancelled is said. A series runs a year at most, so there are not many for a team.
    private static Task<List<ComingMeeting>> MeetingsAsync(DbTx tx, TimeProvider clock, int[] teamIds, int[] groupIds, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            select id as "Id", team_id as "TeamId", group_id as "GroupId", starts_at as "StartsAt", timezone::text as "Timezone"
            from access.meetings
            where (team_id = any({teamIds}) or group_id = any({groupIds})) and status = 'planned' and starts_at > {clock.GetUtcNow()}
            order by starts_at, id
            """,
            row => new ComingMeeting(row.Int("Id"), row.IntOrNull("TeamId"), row.IntOrNull("GroupId"), row.Instant("StartsAt"), row.Text("Timezone")),
            ct);
}
