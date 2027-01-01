using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The checked values of a new group.</summary>
internal sealed record NewGroup(string Name, int Gender, int[] TeamIds);

/// <summary>The checked values of a change to a group; null is unchanged, and <paramref name="HasLead"/> with no <paramref name="LeadToken"/> clears the lead.</summary>
internal sealed record GroupEdit(string? Name, int[]? TeamIds, bool HasLead, int? LeadToken, string? Rhythm = null);

/// <summary>The checks and the write of each change to a group, on the caller's transaction, as <see cref="TeamWrites"/> for teams.</summary>
internal static class GroupWrites
{
    private const string NothingSent = "Send a name, team_ids, a lead_token or a rhythm.";

    public static Outcome<NewGroup> ReadNew(JsonBody body)
    {
        var name = TeamInput.Name(body);
        var gender = TeamInput.Gender(body);
        var teamIds = body.Has("team_ids") ? TeamInput.TeamIds(body) : Outcome<int[]>.Ok([]);
        var invalid = name.Refusal ?? gender.Refusal ?? teamIds.Refusal;
        return invalid is not null ? Outcome<NewGroup>.Fail(invalid) : Outcome<NewGroup>.Ok(new NewGroup(name.Value!, gender.Value, teamIds.Value!));
    }

    public static Outcome<GroupEdit> ReadEdit(JsonBody body)
    {
        if (!body.Has("name") && !body.Has("team_ids") && !body.Has("lead_token") && !body.Has("rhythm"))
        {
            return Outcome<GroupEdit>.Fail(StatusCodes.Status422UnprocessableEntity, NothingSent);
        }

        var name = body.Has("name") ? TeamInput.Name(body) : default;
        var teamIds = body.Has("team_ids") ? TeamInput.TeamIds(body) : default;
        var names = body.Has("lead_token") && body.Get("lead_token").ValueKind != JsonValueKind.Null;
        var lead = names ? TeamInput.Token(body, "lead_token") : default;
        var rhythm = body.Has("rhythm") ? TeamInput.Rhythm(body) : default;
        var invalid = name.Refusal ?? teamIds.Refusal ?? lead.Refusal ?? rhythm.Refusal;
        return invalid is not null
            ? Outcome<GroupEdit>.Fail(invalid)
            : Outcome<GroupEdit>.Ok(new GroupEdit(name.Value, body.Has("team_ids") ? teamIds.Value : null, body.Has("lead_token"), names ? lead.Value : null, rhythm.Value));
    }

    /// <summary>The new group's id; 403 for a side the actor does not reach, 422 for a team that cannot be in it.</summary>
    public static async Task<Outcome<int>> CreateAsync(DbTx tx, TimeProvider clock, TeamActor actor, NewGroup group, CancellationToken ct)
    {
        if (!actor.Genders.Contains(group.Gender))
        {
            return Outcome<int>.Fail(StatusCodes.Status403Forbidden, TeamGuard.NotThatSide);
        }

        await GroupStore.LockAsync(tx, ct);
        if (await GroupStore.RefuseTeamsAsync(tx, group.TeamIds, group.Gender, ct) is { } badTeams)
        {
            return Outcome<int>.Fail(badTeams);
        }

        var id = await tx.ScalarAsync<int>(
            $"insert into access.team_groups (name, gender, created_by, created_at) values ({group.Name}, {group.Gender}, {actor.UserId}, {clock.GetUtcNow()}) returning id",
            ct);
        await GroupStore.RecordAsync(tx, clock, new GroupFact(id!.Value, "created", actor.UserId), null, group.Name, ct);
        foreach (var teamId in group.TeamIds)
        {
            await GroupStore.AddTeamAsync(tx, clock, id.Value, teamId, actor.UserId, ct);
        }

        return Outcome<int>.Ok(id.Value);
    }

    public static async Task<Refusal?> ChangeAsync(DbTx tx, TimeProvider clock, TeamActor actor, int groupId, GroupEdit edit, CancellationToken ct)
    {
        await GroupStore.LockAsync(tx, ct);
        var (group, closedOrMissing) = await GroupStore.OpenAsync(tx, groupId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        if (edit.TeamIds is not null && await GroupStore.RefuseTeamsAsync(tx, edit.TeamIds, group!.Gender, ct) is { } badTeams)
        {
            return badTeams;
        }

        // The new rows below share-lock their teams' rows. Those are taken first, lowest id first, because a team write holds its team's row while it waits for a member's lock.
        if (edit.TeamIds is not null)
        {
            await LockTeamsAsync(tx, group!.Id, edit.TeamIds, ct);
        }

        // Before any write, so that the member's lock is taken while no row of the group is held.
        if (edit.LeadToken is int chosen && chosen != await LeadAsync(tx, group!.Id, ct))
        {
            await MemberLock.TakeAsync(tx, chosen, ct);
            if (!await TeamPeople.ExistsAsync(tx, chosen, ct))
            {
                return new Refusal(StatusCodes.Status404NotFound, TeamPeople.NotFound);
            }
        }

        if (edit.Name is not null && !string.Equals(edit.Name, group!.Name, StringComparison.Ordinal))
        {
            await tx.ExecuteAsync($"update access.team_groups set name = {edit.Name} where id = {group.Id}", ct);
            await GroupStore.RecordAsync(tx, clock, new GroupFact(group.Id, "renamed", actor.UserId), group.Name, edit.Name, ct);
        }

        if (edit.TeamIds is not null)
        {
            await SetTeamsAsync(tx, clock, group!.Id, edit.TeamIds, actor.UserId, ct);
        }

        if (edit.HasLead)
        {
            await SetLeadAsync(tx, clock, group!.Id, edit.LeadToken, actor.UserId, ct);
        }

        if (edit.Rhythm is not null && edit.Rhythm != group!.Rhythm)
        {
            await tx.ExecuteAsync($"update access.team_groups set rhythm = {edit.Rhythm}, rhythm_set_at = {clock.GetUtcNow()} where id = {group.Id}", ct);
            await GroupStore.RecordAsync(tx, clock, new GroupFact(group.Id, "rhythm_changed", actor.UserId), group.Rhythm, edit.Rhythm, ct);
        }

        return null;
    }

    /// <summary>Its coming meetings are cancelled, the group lets its teams go and is closed, with one change "closed"; the teams stand unchanged.</summary>
    public static async Task<Refusal?> CloseAsync(DbTx tx, TimeProvider clock, TeamActor actor, int groupId, CancellationToken ct)
    {
        await GroupStore.LockAsync(tx, ct);
        var (group, closedOrMissing) = await GroupStore.OpenAsync(tx, groupId, actor.Genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing;
        }

        var operatorId = actor.UserId;
        var now = clock.GetUtcNow();
        await MeetingStore.CancelComingAsync(tx, clock, null, group!.Id, "The group was closed.", operatorId, ct);
        await tx.ExecuteAsync($"update access.team_group_teams set ended_at = {now}, ended_by = {operatorId} where group_id = {group!.Id} and ended_at is null", ct);
        await tx.ExecuteAsync($"update access.team_groups set closed_at = {now}, closed_by = {operatorId} where id = {group.Id}", ct);
        await GroupStore.RecordAsync(tx, clock, new GroupFact(group.Id, "closed", operatorId), null, null, ct);
        return null;
    }

    private static async Task LockTeamsAsync(DbTx tx, int groupId, int[] teamIds, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ListAsync(
            $"""
            select id as "Id" from access.teams
            where id = any({teamIds}) or id in (select team_id from access.team_group_teams where group_id = {groupId} and ended_at is null)
            order by id for key share
            """,
            row => row.Int("Id"),
            ct);
    }

    private static async Task<int?> LeadAsync(DbTx tx, int groupId, CancellationToken ct) =>
        (await tx.ListAsync($"""select lead_token as "Lead" from access.team_groups where id = {groupId}""", row => row.IntOrNull("Lead"), ct))[0];

    // The row is locked here, so that the lead recorded as removed is the one replaced: an account deletion clearing it either came first or waits.
    private static async Task SetLeadAsync(DbTx tx, TimeProvider clock, int groupId, int? lead, int operatorId, CancellationToken ct)
    {
        var held = (await tx.ListAsync($"""select lead_token as "Lead" from access.team_groups where id = {groupId} for update""", row => row.IntOrNull("Lead"), ct))[0];
        if (held == lead)
        {
            return;
        }

        await tx.ExecuteAsync($"update access.team_groups set lead_token = {lead} where id = {groupId}", ct);
        if (held is int old)
        {
            await GroupStore.RecordAsync(tx, clock, new GroupFact(groupId, "lead_removed", operatorId, Token: old), null, null, ct);
        }

        if (lead is int next)
        {
            await GroupStore.RecordAsync(tx, clock, new GroupFact(groupId, "lead_set", operatorId, Token: next), null, null, ct);
        }
    }

    private static async Task SetTeamsAsync(DbTx tx, TimeProvider clock, int groupId, int[] teamIds, int operatorId, CancellationToken ct)
    {
        var held = await tx.ListAsync(
            $"""select team_id as "TeamId" from access.team_group_teams where group_id = {groupId} and ended_at is null order by team_id""",
            row => row.Int("TeamId"),
            ct);
        foreach (var teamId in teamIds.Except(held))
        {
            await GroupStore.AddTeamAsync(tx, clock, groupId, teamId, operatorId, ct);
        }

        foreach (var teamId in held.Except(teamIds))
        {
            await tx.ExecuteAsync(
                $"update access.team_group_teams set ended_at = {clock.GetUtcNow()}, ended_by = {operatorId} where group_id = {groupId} and team_id = {teamId} and ended_at is null",
                ct);
            await GroupStore.RecordAsync(tx, clock, new GroupFact(groupId, "team_removed", operatorId, TeamId: teamId), null, null, ct);
        }
    }
}
