using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>
/// One change asked for, its values checked: what must be locked before any write (the groups' lock, these teams, groups and members) and the write itself,
/// which answers a refusal or the id of the team or group it opened.
/// </summary>
internal sealed record TeamStep(Func<DbTx, TimeProvider, TeamActor, CancellationToken, Task<(Refusal? Refused, int? Team, int? Group)>> Apply)
{
    public bool GroupsLock { get; init; }

    public int[] Teams { get; init; } = [];

    public int[] Members { get; init; } = [];

    /// <summary>A team that is closed: everybody it holds is reached.</summary>
    public int? ClosedTeam { get; init; }

    public int? Group { get; init; }

    /// <summary>The group is closed: everybody it holds is reached.</summary>
    public bool ClosesGroup { get; init; }

    /// <summary>The lead of the group changes: the one it has is reached.</summary>
    public bool ChangesLead { get; init; }
}

/// <summary>
/// Reading a change asked for. Ids of teams and groups and the member numbers stand where the routes have them in the path or the body;
/// the other values are read by the routes' own checks, so a refusal is in the same words.
/// </summary>
internal static class TeamSteps
{
    private const string FindPerson = "Give the member number, not a name: find the person first.";
    private const string FindTeam = "Give the number of the team or group, not a name: find it first.";
    private const string AlreadyThere = "They are already in this team.";

    private static readonly Dictionary<string, (string[] Fields, Func<JsonBody, Outcome<TeamStep>> Read)> ByAction = new(StringComparer.Ordinal)
    {
        ["open_team"] = (["name", "gender"], OpenTeam),
        ["change_team"] = (["team_id", "name", "gender"], ChangeTeam),
        ["close_team"] = (["team_id"], CloseTeam),
        ["open_group"] = (["name", "gender", "team_ids"], OpenGroup),
        ["change_group"] = (["group_id", "name", "team_ids", "lead_token"], ChangeGroup),
        ["close_group"] = (["group_id"], CloseGroup),
        ["add_member"] = (["team_id", "token", "position"], AddMember),
        ["move_member"] = (["team_id", "to_team_id", "token", "position"], MoveMember),
        ["change_position"] = (["team_id", "token", "position"], ChangePosition),
        ["remove_member"] = (["team_id", "token"], RemoveMember),
        ["set_stand_in"] = (["team_id", "token", "stand_in"], SetStandIn),
        ["remove_stand_in"] = (["team_id", "token"], RemoveStandIn),
        ["set_rhythm"] = (["team_id", "group_id", "rhythm"], SetRhythm),
    };

    public static IReadOnlyList<string> Actions { get; } = [.. ByAction.Keys];

    public static Outcome<TeamStep> Read(TeamChangeAsk change)
    {
        if (!ByAction.TryGetValue(change.Action, out var action))
        {
            return Invalid("Unknown action");
        }

        if (change.Values.ValueKind != JsonValueKind.Object)
        {
            return Invalid("Each change must be an object");
        }

        var parsed = JsonBody.Parse(System.Text.Encoding.UTF8.GetBytes(change.Values.GetRawText()));
        if (!parsed.IsSuccess)
        {
            return Invalid(parsed.Error!);
        }

        if (NameForNumber(change.Values) is { } name)
        {
            return Invalid(name);
        }

        var unknown = change.Values.EnumerateObject().Select(p => p.Name).FirstOrDefault(p => !action.Fields.Contains(p, StringComparer.Ordinal));
        return unknown is null ? action.Read(parsed.Value!) : Invalid("Unknown field: " + (unknown.Length <= 100 ? unknown : unknown[..100]));
    }

    // Nothing is chosen for a name, however few match it: the app finds the number and asks which (REP-R177).
    private static string? NameForNumber(JsonElement values)
    {
        foreach (var property in values.EnumerateObject())
        {
            var value = property.Value;
            if (property.Name is "token" or "lead_token" or "stand_in" && value.ValueKind == JsonValueKind.String)
            {
                return FindPerson;
            }

            if ((property.Name is "team_id" or "to_team_id" or "group_id" && value.ValueKind == JsonValueKind.String)
                || (property.Name == "team_ids" && value.ValueKind == JsonValueKind.Array && value.EnumerateArray().Any(i => i.ValueKind == JsonValueKind.String)))
            {
                return FindTeam;
            }
        }

        return null;
    }

    private static Outcome<TeamStep> Invalid(string detail) => Outcome<TeamStep>.Fail(422, detail);

    // A number the routes have in the path: any whole number, and the write refuses what is not there.
    private static Outcome<int> Number(JsonBody body, string field)
    {
        var value = body.Get(field);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? Outcome<int>.Ok(number)
            : Outcome<int>.Fail(422, $"{field} must be a number.");
    }

    // The one value of the team's or the group's edit that has an action of its own.
    private static Outcome<TeamStep> SetRhythm(JsonBody body)
    {
        if (body.Has("team_id") == body.Has("group_id"))
        {
            return Invalid("Give a team_id or a group_id.");
        }

        var id = Number(body, body.Has("team_id") ? "team_id" : "group_id");
        var rhythm = TeamInput.Rhythm(body);
        if ((id.Refusal ?? rhythm.Refusal) is { } invalid)
        {
            return Outcome<TeamStep>.Fail(invalid);
        }

        var team = new TeamEdit(null, null, rhythm.Value);
        var group = new GroupEdit(null, null, false, null, rhythm.Value);
        return Outcome<TeamStep>.Ok(body.Has("team_id")
            ? new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.ChangeAsync(tx, clock, actor, id.Value, team, ct), null, null)) { Teams = [id.Value] }
            : new TeamStep(async (tx, clock, actor, ct) => (await GroupWrites.ChangeAsync(tx, clock, actor, id.Value, group, ct), null, null)) { GroupsLock = true, Group = id.Value });
    }

    private static Outcome<TeamStep> OpenTeam(JsonBody body)
    {
        var (team, invalid) = TeamWrites.ReadNew(body);
        return invalid is not null
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) =>
            {
                var id = await TeamWrites.CreateAsync(tx, clock, actor, team!, ct);
                return (id.Refusal, id.Failed ? null : id.Value, null);
            }));
    }

    private static Outcome<TeamStep> ChangeTeam(JsonBody body)
    {
        var id = Number(body, "team_id");
        var edit = TeamWrites.ReadEdit(body);
        return (id.Refusal ?? edit.Refusal) is { } invalid
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.ChangeAsync(tx, clock, actor, id.Value, edit.Value!, ct), null, null))
            {
                GroupsLock = edit.Value!.Gender is not null,
                Teams = [id.Value],
            });
    }

    private static Outcome<TeamStep> CloseTeam(JsonBody body)
    {
        var id = Number(body, "team_id");
        return id.Failed
            ? Outcome<TeamStep>.Fail(id.Refusal!)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.CloseAsync(tx, clock, actor, id.Value, ct), null, null))
            {
                GroupsLock = true,
                Teams = [id.Value],
                ClosedTeam = id.Value,
            });
    }

    private static Outcome<TeamStep> OpenGroup(JsonBody body)
    {
        var (group, invalid) = GroupWrites.ReadNew(body);
        return invalid is not null
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) =>
            {
                var id = await GroupWrites.CreateAsync(tx, clock, actor, group!, ct);
                return (id.Refusal, null, id.Failed ? null : id.Value);
            })
            {
                GroupsLock = true,
                Teams = group!.TeamIds,
            });
    }

    private static Outcome<TeamStep> ChangeGroup(JsonBody body)
    {
        var id = Number(body, "group_id");
        var edit = GroupWrites.ReadEdit(body);
        return (id.Refusal ?? edit.Refusal) is { } invalid
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await GroupWrites.ChangeAsync(tx, clock, actor, id.Value, edit.Value!, ct), null, null))
            {
                GroupsLock = true,
                Group = id.Value,
                Teams = edit.Value!.TeamIds ?? [],
                Members = edit.Value.LeadToken is int lead ? [lead] : [],
                ChangesLead = edit.Value.HasLead,
            });
    }

    private static Outcome<TeamStep> CloseGroup(JsonBody body)
    {
        var id = Number(body, "group_id");
        return id.Failed
            ? Outcome<TeamStep>.Fail(id.Refusal!)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await GroupWrites.CloseAsync(tx, clock, actor, id.Value, ct), null, null))
            {
                GroupsLock = true,
                Group = id.Value,
                ClosesGroup = true,
            });
    }

    private static Outcome<TeamStep> AddMember(JsonBody body)
    {
        var id = Number(body, "team_id");
        var member = TeamWrites.ReadMember(body);
        return (id.Refusal ?? member.Refusal) is { } invalid
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.AddMemberAsync(tx, clock, actor, id.Value, member.Value!, ct), null, null))
            {
                Teams = [id.Value],
                Members = [member.Value!.Token],
            });
    }

    // Out of one team and into the other: a refusal of either leaves both as they were.
    private static Outcome<TeamStep> MoveMember(JsonBody body)
    {
        var from = Number(body, "team_id");
        var to = Number(body, "to_team_id");
        var member = TeamWrites.ReadMember(body);
        if ((from.Refusal ?? to.Refusal ?? member.Refusal) is { } invalid)
        {
            return Outcome<TeamStep>.Fail(invalid);
        }

        return from.Value == to.Value
            ? Invalid(AlreadyThere)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) =>
            {
                var refused = await TeamWrites.RemoveMemberAsync(tx, clock, actor, from.Value, member.Value!.Token, ct)
                    ?? await TeamWrites.AddMemberAsync(tx, clock, actor, to.Value, member.Value, ct);
                return (refused, null, null);
            })
            {
                Teams = [from.Value, to.Value],
                Members = [member.Value!.Token],
            });
    }

    private static Outcome<TeamStep> ChangePosition(JsonBody body)
    {
        var id = Number(body, "team_id");
        var token = Number(body, "token");
        var position = TeamInput.Position(body);
        return (id.Refusal ?? token.Refusal ?? position.Refusal) is { } invalid
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.ChangePositionAsync(tx, clock, actor, id.Value, token.Value, position.Value!, ct), null, null))
            {
                Teams = [id.Value],
                Members = [token.Value],
            });
    }

    private static Outcome<TeamStep> RemoveMember(JsonBody body)
    {
        var id = Number(body, "team_id");
        var token = Number(body, "token");
        return (id.Refusal ?? token.Refusal) is { } invalid
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.RemoveMemberAsync(tx, clock, actor, id.Value, token.Value, ct), null, null))
            {
                Teams = [id.Value],
                Members = [token.Value],
            });
    }

    private static Outcome<TeamStep> SetStandIn(JsonBody body)
    {
        var id = Number(body, "team_id");
        var coordinator = Number(body, "token");
        if ((id.Refusal ?? coordinator.Refusal) is { } invalid)
        {
            return Outcome<TeamStep>.Fail(invalid);
        }

        // As the route: a choice that is no member number is refused after the coordinator's checks.
        var chosen = TeamInput.Token(body, "stand_in");
        var standIn = chosen.Failed ? 0 : chosen.Value;
        return Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.SetStandInAsync(tx, clock, actor, id.Value, coordinator.Value, standIn, ct), null, null))
        {
            Teams = [id.Value],
            Members = [coordinator.Value, standIn],
        });
    }

    private static Outcome<TeamStep> RemoveStandIn(JsonBody body)
    {
        var id = Number(body, "team_id");
        var coordinator = Number(body, "token");
        return (id.Refusal ?? coordinator.Refusal) is { } invalid
            ? Outcome<TeamStep>.Fail(invalid)
            : Outcome<TeamStep>.Ok(new TeamStep(async (tx, clock, actor, ct) => (await TeamWrites.RemoveStandInAsync(tx, clock, actor, id.Value, coordinator.Value, ct), null, null))
            {
                Teams = [id.Value],
                Members = [coordinator.Value],
            });
    }
}
