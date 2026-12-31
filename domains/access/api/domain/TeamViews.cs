using System.Text.Json.Serialization;

namespace Tsr.Access.Api.Domain;

// The shapes of the team routes (spec/api.yaml).

internal sealed record TeamParent(int Id, string Name);

internal sealed record TeamMemberView(int Token, string Name, string Position);

internal sealed record TeamView(
    int Id,
    string Name,
    int Gender,
    TeamParent? Parent,
    [property: JsonPropertyName("has_had_members")] bool HasHadMembers,
    IReadOnlyList<TeamMemberView> Members);

/// <summary>What every write to one team answers.</summary>
internal sealed record TeamAnswer(TeamView Team);

internal sealed record PersonTeam(
    [property: JsonPropertyName("team_id")] int TeamId,
    [property: JsonPropertyName("team_name")] string TeamName,
    int Gender,
    string Position);

/// <summary>A person as HR finds them: no phone, no email address, classes by code only.</summary>
internal sealed record Person(int Token, string Name, string? City, IReadOnlyList<string> Attends, IReadOnlyList<string> Teaches, IReadOnlyList<PersonTeam> Teams);
