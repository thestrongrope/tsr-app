using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The teams and groups the changes can reach: what is locked first and what is compared before and after.</summary>
internal sealed class TeamScope(HashSet<int> teams, HashSet<int> groups)
{
    public HashSet<int> Teams { get; } = teams;

    public HashSet<int> Groups { get; } = groups;

    public void Add(int? team, int? group)
    {
        if (team is int newTeam)
        {
            Teams.Add(newTeam);
        }

        if (group is int newGroup)
        {
            Groups.Add(newGroup);
        }
    }
}

/// <summary>A coming meeting, and whose it is.</summary>
internal sealed record ComingMeeting(int Id, int? TeamId, int? GroupId, DateTimeOffset StartsAt, string Timezone);

/// <summary>The teams, groups and coming meetings in reach, at one moment inside the transaction.</summary>
internal sealed record TeamSnapshot(Dictionary<int, TeamView> Teams, Dictionary<int, GroupView> Groups, List<ComingMeeting> Meetings)
{
    private const int MaxMeetings = 1000;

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

    public static async Task<TeamSnapshot> ReadAsync(DbTx tx, TimeProvider clock, int[] genders, TeamScope scope, CancellationToken ct)
    {
        var teams = (await TeamStore.ViewsAsync(tx, genders, null, ct)).Where(t => scope.Teams.Contains(t.Id)).ToDictionary(t => t.Id);
        var groups = (await GroupStore.ViewsAsync(tx, genders, null, null, ct)).Where(g => scope.Groups.Contains(g.Id)).ToDictionary(g => g.Id);
        int[] teamIds = [.. scope.Teams];
        int[] groupIds = [.. scope.Groups];
        var meetings = await tx.ListAsync(
            $"""
            select id as "Id", team_id as "TeamId", group_id as "GroupId", starts_at as "StartsAt", timezone::text as "Timezone"
            from access.meetings
            where (team_id = any({teamIds}) or group_id = any({groupIds})) and status = 'planned' and starts_at > {clock.GetUtcNow()}
            order by starts_at, id
            limit {MaxMeetings}
            """,
            row => new ComingMeeting(row.Int("Id"), row.IntOrNull("TeamId"), row.IntOrNull("GroupId"), row.Instant("StartsAt"), row.Text("Timezone")),
            ct);
        return new TeamSnapshot(teams, groups, meetings);
    }
}
