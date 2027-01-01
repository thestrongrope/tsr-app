using System.Text.Json.Serialization;

namespace Tsr.Access.Api.Domain;

// The shapes of the team routes (spec/api.yaml).

internal sealed record StandInPerson(int Token, string Name);

internal sealed record TeamMemberView(int Token, string Name, string Position, [property: JsonPropertyName("stand_in")] StandInPerson? StandIn);

internal sealed record TeamView(
    int Id,
    string Name,
    int Gender,
    [property: JsonPropertyName("has_had_members")] bool HasHadMembers,
    IReadOnlyList<TeamMemberView> Members,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rhythm = null);

internal sealed record GroupTeam(int Id, string Name);

/// <summary>That they stand in for a coordinator of one of the group's teams. <paramref name="ForToken"/> is not sent.</summary>
internal sealed record StandsIn([property: JsonPropertyName("team_id")] int TeamId, string For, [property: JsonIgnore] int ForToken);

/// <summary><paramref name="Coordinates"/>: the ids of the group's teams they coordinate now; <paramref name="Lead"/>: HR chose them to lead the group.</summary>
internal sealed record GroupPerson(
    int Token, string Name, bool Lead, IReadOnlyList<int> Coordinates, [property: JsonPropertyName("stands_in")] IReadOnlyList<StandsIn> StandsIn);

internal sealed record GroupView(
    int Id, string Name, int Gender, IReadOnlyList<GroupTeam> Teams, IReadOnlyList<GroupPerson> People,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Rhythm = null);

/// <summary>What every write to one group answers.</summary>
internal sealed record GroupAnswer(GroupView Group);

/// <summary>What closing a team or a group answers.</summary>
internal sealed record ClosedAnswer(bool Closed);

/// <summary>The present teams and groups of the sides named: GET /admin/teams, and the same narrowed for a connected AI app.</summary>
internal sealed record TeamsAnswer(IReadOnlyList<int> Genders, IReadOnlyList<TeamView> Teams, IReadOnlyList<GroupView> Groups);

/// <summary>What every write to one team answers.</summary>
internal sealed record TeamAnswer(TeamView Team);

internal sealed record PersonTeam(
    [property: JsonPropertyName("team_id")] int TeamId,
    [property: JsonPropertyName("team_name")] string TeamName,
    int Gender,
    string Position);

/// <summary>A person as HR finds them: no phone, no email address, classes by code only.</summary>
internal sealed record Person(int Token, string Name, string? City, IReadOnlyList<string> Attends, IReadOnlyList<string> Teaches, IReadOnlyList<PersonTeam> Teams);
