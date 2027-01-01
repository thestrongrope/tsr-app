using System.Globalization;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>Who makes a change to teams or groups: the user, and the sides they reach.</summary>
internal sealed record TeamActor(int UserId, int[] Genders);

/// <summary>The checked values of a new team.</summary>
internal sealed record NewTeam(string Name, int Gender);

/// <summary>The checked values of a change to a team; null is unchanged.</summary>
internal sealed record TeamEdit(string? Name, int? Gender, string? Rhythm = null);

/// <summary>The checked values of a new membership.</summary>
internal sealed record NewMember(int Token, string Position);

/// <summary>
/// The checks and the write of each change to a team, on the caller's transaction: the /admin/teams routes and a change proposed through an AI app (<see cref="TeamChanges"/>) both come here,
/// so there is one copy of the rules. A refusal leaves the transaction to be rolled back.
/// </summary>
internal static class TeamWrites
{
    private const string NothingSent = "Send a name, a gender or a rhythm.";
    private const string SideFixed = "The side cannot change once the team has had members";
    private const string InAGroup = "The side cannot change while the team is in a group.";
    private const string AlreadyIn = "They are already in this team.";
    private const string NoStandIn = "They have no stand-in.";

    public static Outcome<NewTeam> ReadNew(JsonBody body)
    {
        var name = TeamInput.Name(body);
        var gender = TeamInput.Gender(body);
        var invalid = name.Refusal ?? gender.Refusal;
        return invalid is not null ? Outcome<NewTeam>.Fail(invalid) : Outcome<NewTeam>.Ok(new NewTeam(name.Value!, gender.Value));
    }

    public static Outcome<TeamEdit> ReadEdit(JsonBody body)
    {
        if (!body.Has("name") && !body.Has("gender") && !body.Has("rhythm"))
        {
            return Outcome<TeamEdit>.Fail(StatusCodes.Status422UnprocessableEntity, NothingSent);
        }

        var name = body.Has("name") ? TeamInput.Name(body) : default;
        var gender = body.Has("gender") ? TeamInput.Gender(body) : default;
        var rhythm = body.Has("rhythm") ? TeamInput.Rhythm(body) : default;
        var invalid = name.Refusal ?? gender.Refusal ?? rhythm.Refusal;
        return invalid is not null
            ? Outcome<TeamEdit>.Fail(invalid)
            : Outcome<TeamEdit>.Ok(new TeamEdit(name.Value, body.Has("gender") ? gender.Value : null, rhythm.Value));
    }

    public static Outcome<NewMember> ReadMember(JsonBody body)
    {
        var token = TeamInput.Token(body);
        var position = TeamInput.Position(body);
        var invalid = token.Refusal ?? position.Refusal;
        return invalid is not null ? Outcome<NewMember>.Fail(invalid) : Outcome<NewMember>.Ok(new NewMember(token.Value, position.Value!));
    }

    /// <summary>The new team's id; 403 for a side the actor does not reach.</summary>
    public static async Task<Outcome<int>> CreateAsync(DbTx tx, TimeProvider clock, TeamActor actor, NewTeam team, CancellationToken ct)
    {
        if (!actor.Genders.Contains(team.Gender))
        {
            return Outcome<int>.Fail(StatusCodes.Status403Forbidden, TeamGuard.NotThatSide);
        }

        var id = await tx.ScalarAsync<int>(
            $"insert into access.teams (name, gender, created_by, created_at) values ({team.Name}, {team.Gender}, {actor.UserId}, {clock.GetUtcNow()}) returning id",
            ct);
        await TeamStore.RecordAsync(tx, clock, new ChangedFact(id!.Value, "created", null, actor.UserId), null, team.Name, ct);
        return Outcome<int>.Ok(id.Value);
    }

    /// <summary>The groups' lock (when a gender is sent), the team's row, then what changed; a side changes only while the team has had no member and is in no group.</summary>
    public static async Task<Refusal?> ChangeAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, TeamEdit edit, CancellationToken ct)
    {
        if (edit.Gender is not null)
        {
            await GroupStore.LockAsync(tx, ct);
        }

        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        var next = team! with
        {
            Name = edit.Name ?? team.Name,
            Gender = edit.Gender ?? team.Gender,
            Rhythm = edit.Rhythm ?? team.Rhythm,
        };
        if (await RefuseSideAsync(tx, team, next, actor.Genders, ct) is { } refused)
        {
            return refused;
        }

        await SaveAsync(tx, clock, team, next, actor.UserId, ct);
        return null;
    }

    /// <summary>Coming meetings are cancelled, every live membership and standing in ends, the team leaves every group and is closed.</summary>
    public static async Task<Refusal?> CloseAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, CancellationToken ct)
    {
        await GroupStore.LockAsync(tx, ct);
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        var operatorId = actor.UserId;
        var now = clock.GetUtcNow();
        // While the members still stand, so that those invited to a coming meeting are written down and see it cancelled.
        await MeetingStore.CancelComingAsync(tx, clock, team!.Id, null, "The team was closed.", operatorId, ct);
        var ended = await tx.ListAsync(
            $"""
            update access.team_members set ended_at = {now}, ended_by = {operatorId}
            where team_id = {team!.Id} and ended_at is null
            returning token as "Token", position::text as "Position"
            """,
            row => (Token: row.Int("Token"), Position: row.Text("Position")),
            ct);
        foreach (var (token, position) in ended)
        {
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "member_removed", token, operatorId), position, null, ct);
        }

        // Ended with the team, after the memberships (the order an account deletion takes them in); only "closed" is recorded.
        await tx.ExecuteAsync($"update access.team_stand_ins set ended_at = {now}, ended_by = {operatorId} where team_id = {team.Id} and ended_at is null", ct);
        var groups = await tx.ListAsync(
            $"""
            update access.team_group_teams set ended_at = {now}, ended_by = {operatorId}
            where team_id = {team.Id} and ended_at is null
            returning group_id as "GroupId"
            """,
            row => row.Int("GroupId"),
            ct);
        foreach (var groupId in groups)
        {
            await GroupStore.RecordAsync(tx, clock, new GroupFact(groupId, "team_removed", operatorId, TeamId: team.Id), null, null, ct);
        }

        await tx.ExecuteAsync($"update access.teams set closed_at = {now}, closed_by = {operatorId} where id = {team.Id}", ct);
        await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "closed", null, operatorId), null, null, ct);
        return null;
    }

    public static async Task<Refusal?> AddMemberAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, NewMember member, CancellationToken ct)
    {
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        await MemberLock.TakeAsync(tx, member.Token, ct);
        if (!await TeamPeople.ExistsAsync(tx, member.Token, ct))
        {
            return new Refusal(StatusCodes.Status404NotFound, TeamPeople.NotFound);
        }

        var added = await tx.ScalarAsync<int>(
            $"""
            insert into access.team_members (team_id, token, position, added_by, added_at)
            values ({team!.Id}, {member.Token}, {member.Position}, {actor.UserId}, {clock.GetUtcNow()})
            on conflict (team_id, token) where ended_at is null do nothing
            returning id
            """,
            ct);
        if (added is null)
        {
            return new Refusal(StatusCodes.Status409Conflict, AlreadyIn);
        }

        await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "member_added", member.Token, actor.UserId), null, member.Position, ct);
        return null;
    }

    /// <summary>The same position writes nothing.</summary>
    public static async Task<Refusal?> ChangePositionAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, int member, string position, CancellationToken ct)
    {
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        var held = await tx.ListAsync(
            $"""select position::text as "Position" from access.team_members where team_id = {team!.Id} and token = {member} and ended_at is null for update""",
            row => row.Text("Position"),
            ct);
        if (held.Count == 0)
        {
            return new Refusal(StatusCodes.Status404NotFound, TeamStore.NotInTeam);
        }

        if (held[0] != position)
        {
            await tx.ExecuteAsync($"update access.team_members set position = {position} where team_id = {team.Id} and token = {member} and ended_at is null", ct);
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "position_changed", member, actor.UserId), held[0], position, ct);
            // One who stops coordinating has no stand-in; one who becomes a coordinator stands in for nobody.
            await StandInStore.EndAsync(
                tx, clock, team.Id, held[0] == "coordinator" ? member : null, position == "coordinator" ? member : null, actor.UserId, ct);
        }

        return null;
    }

    /// <summary>The membership ends, and with it any standing in by or for them; the row stays.</summary>
    public static async Task<Refusal?> RemoveMemberAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, int member, CancellationToken ct)
    {
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        var ended = await tx.ListAsync(
            $"""
            update access.team_members set ended_at = {clock.GetUtcNow()}, ended_by = {actor.UserId}
            where team_id = {team!.Id} and token = {member} and ended_at is null
            returning position::text as "Position"
            """,
            row => row.Text("Position"),
            ct);
        if (ended.Count == 0)
        {
            return new Refusal(StatusCodes.Status404NotFound, TeamStore.NotInTeam);
        }

        await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "member_removed", member, actor.UserId), ended[0], null, ct);
        await StandInStore.EndAsync(tx, clock, team.Id, member, member, actor.UserId, ct);
        return null;
    }

    /// <summary>A <paramref name="standIn"/> of 0 stands for a choice that names nobody: it is refused after the coordinator's checks.</summary>
    public static async Task<Refusal?> SetStandInAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, int coordinator, int standIn, CancellationToken ct)
    {
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        return closedOrMissing ?? await StandInStore.SetAsync(tx, clock, team!.Id, coordinator, standIn, actor.UserId, ct);
    }

    public static async Task<Refusal?> RemoveStandInAsync(DbTx tx, TimeProvider clock, TeamActor actor, int teamId, int coordinator, CancellationToken ct)
    {
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        if (await StandInStore.RefuseCoordinatorAsync(tx, team!.Id, coordinator, ct) is { } refused)
        {
            return refused;
        }

        return await StandInStore.EndAsync(tx, clock, team.Id, coordinator, null, actor.UserId, ct) == 0
            ? new Refusal(StatusCodes.Status404NotFound, NoStandIn)
            : null;
    }

    private static async Task<Refusal?> RefuseSideAsync(DbTx tx, LockedTeam team, LockedTeam next, int[] genders, CancellationToken ct)
    {
        if (next.Gender == team.Gender)
        {
            return null;
        }

        if (!genders.Contains(next.Gender))
        {
            return new Refusal(StatusCodes.Status403Forbidden, TeamGuard.NotThatSide);
        }

        if (team.HasHadMembers)
        {
            return new Refusal(StatusCodes.Status409Conflict, SideFixed);
        }

        // A closed group has let its teams go, so any live row is a present group.
        return await tx.ScalarAsync<int>($"select 1 from access.team_group_teams where team_id = {team.Id} and ended_at is null limit 1", ct) is null
            ? null
            : new Refusal(StatusCodes.Status422UnprocessableEntity, InAGroup);
    }

    private static async Task SaveAsync(DbTx tx, TimeProvider clock, LockedTeam team, LockedTeam next, int operatorId, CancellationToken ct)
    {
        if (!string.Equals(next.Name, team.Name, StringComparison.Ordinal))
        {
            await tx.ExecuteAsync($"update access.teams set name = {next.Name} where id = {team.Id}", ct);
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "renamed", null, operatorId), team.Name, next.Name, ct);
        }

        if (next.Gender != team.Gender)
        {
            await tx.ExecuteAsync($"update access.teams set gender = {next.Gender} where id = {team.Id}", ct);
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "gender_changed", null, operatorId), Text(team.Gender), Text(next.Gender), ct);
        }

        if (next.Rhythm != team.Rhythm)
        {
            await tx.ExecuteAsync($"update access.teams set rhythm = {next.Rhythm}, rhythm_set_at = {clock.GetUtcNow()} where id = {team.Id}", ct);
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "rhythm_changed", null, operatorId), team.Rhythm, next.Rhythm, ct);
        }
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
