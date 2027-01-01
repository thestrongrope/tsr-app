using System.Text.Json.Serialization;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

// The answer of GET /me/teams and of the own stand-in routes. Names only: the one number in it is the membership row's id (member_id), where the caller coordinates the team.

internal sealed record MyTeamsAnswer(IReadOnlyList<MyTeam> Teams, IReadOnlyList<MyGroup> Groups);

internal sealed record MyTeam(
    int Id,
    string Name,
    int Gender,
    string Position,
    IReadOnlyList<Other> Members,
    [property: JsonPropertyName("my_stand_in")] string? MyStandIn,
    [property: JsonPropertyName("you_stand_in_for")] IReadOnlyList<string> YouStandInFor,
    [property: JsonPropertyName("can_schedule")] bool CanSchedule);

internal sealed record Other(string Name, string Position, [property: JsonPropertyName("member_id")] int? MemberId);

internal sealed record MyGroup(int Id, string Name, int Gender, IReadOnlyList<Named> Teams, IReadOnlyList<GroupMate> People, [property: JsonPropertyName("you_lead")] bool YouLead,
    [property: JsonPropertyName("can_schedule")] bool CanSchedule);

internal sealed record Named(string Name);

internal sealed record GroupMate(string Name, bool Lead, IReadOnlyList<string> For);

/// <summary>The caller's present teams and the present groups they are among the people of. A fixed number of queries.</summary>
internal static class MyTeams
{
    public static async Task<MyTeamsAnswer> LoadAsync(DbTx tx, int token, CancellationToken ct)
    {
        // A guest is in none.
        if (token <= 0)
        {
            return new MyTeamsAnswer([], []);
        }

        var mine = await tx.ListAsync(
            $"""
            select t.id as "Id", t.name as "Name", t.gender as "Gender", m.position::text as "Position"
            from access.team_members m
            join access.teams t on t.id = m.team_id
            where m.token = {token} and m.ended_at is null and t.closed_at is null
            order by t.gender, t.name, t.id
            """,
            row => (Id: row.Int("Id"), Name: row.Text("Name"), Gender: row.Int("Gender"), Position: row.Text("Position")),
            ct);
        var members = await TeamStore.MembersAsync(tx, mine.Select(t => t.Id).ToArray(), ct);
        var teams = mine.Select(t => TeamOf(t.Id, t.Name, t.Gender, t.Position, [.. members[t.Id]], token)).ToList();
        // Of either side: a person may lead or stand in whatever their own gender.
        var groups = await GroupStore.ViewsAsync(tx, [AccessEngine.GenderGents, AccessEngine.GenderLadies], null, token, ct);
        return new MyTeamsAnswer(teams, [.. groups.Select(g => GroupOf(g, token))]);
    }

    private static MyTeam TeamOf(int id, string name, int gender, string position, IReadOnlyList<TeamMemberRow> members, int token)
    {
        var coordinates = position == "coordinator";
        return new MyTeam(
            id,
            name,
            gender,
            position,
            [.. members.Where(m => m.Token != token).Select(m => new Other(m.Name, m.Position, coordinates ? m.Id : null))],
            members.FirstOrDefault(m => m.Token == token)?.StandIn?.Name,
            [.. members.Where(m => m.StandIn?.Token == token).Select(m => m.Name)],
            MeetingRights.Of(new MeetingFacts(MeetingRights.Planned, true, position, false, false, false, false, null)).Changes);
    }

    // The others only; one coordinator stood in for in two teams of the group is named once.
    private static MyGroup GroupOf(GroupView group, int token)
    {
        var leads = group.People.Any(p => p.Lead && p.Token == token);
        return new(
            group.Id,
            group.Name,
            group.Gender,
            [.. group.Teams.Select(t => new Named(t.Name))],
            [.. group.People.Where(p => p.Token != token).Select(p => new GroupMate(p.Name, p.Lead, [.. p.StandsIn.DistinctBy(s => s.ForToken).Select(s => s.For)]))],
            leads,
            leads);
    }
}
