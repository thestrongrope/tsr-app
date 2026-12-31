using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamGroupUpdate;

// Slice: PATCH /admin/team-groups/{id} {name?, team_ids?, lead_token?} -> {group}; team_ids is the whole new set ([] empties), lead_token null clears the lead, an absent field is unchanged, none is 422. Sign-in (401),
// teams:manage (403), the body (422), then in one transaction: the groups' lock, the group's row, 404 outside the reach, 409 closed, the teams (422), and for a new lead the member's lock
// (class 6001) and the member (404). One change and one event per changed fact (a change of lead is "lead_removed" and "lead_set"); nothing changed writes none. The side of a group never changes. Contract: spec/api.yaml.

internal static class AdminTeamGroupUpdateSlice
{
    private const string NothingSent = "Send a name, team_ids or a lead_token.";

    private sealed record Sent(string? Name, int[]? TeamIds, bool HasLead, int? LeadToken);

    public static IEndpointRouteBuilder MapAdminTeamGroupUpdate(this IEndpointRouteBuilder routes)
    {
        routes.MapPatch("/admin/team-groups/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var sent = Read(body!);
        return sent.Refusal is not null
            ? sent.Refusal.ToResult()
            : await WriteAsync(source, clock, AdminMembers.IdOf(id), sent.Value!, context.GetCaller()!.UserId, genders!, ct);
    }

    private static Outcome<Sent> Read(JsonBody body)
    {
        if (!body.Has("name") && !body.Has("team_ids") && !body.Has("lead_token"))
        {
            return Outcome<Sent>.Fail(StatusCodes.Status422UnprocessableEntity, NothingSent);
        }

        var name = body.Has("name") ? TeamInput.Name(body) : default;
        var teamIds = body.Has("team_ids") ? TeamInput.TeamIds(body) : default;
        var names = body.Has("lead_token") && body.Get("lead_token").ValueKind != JsonValueKind.Null;
        var lead = names ? TeamInput.Token(body, "lead_token") : default;
        var invalid = name.Refusal ?? teamIds.Refusal ?? lead.Refusal;
        return invalid is not null
            ? Outcome<Sent>.Fail(invalid)
            : Outcome<Sent>.Ok(new Sent(name.Value, body.Has("team_ids") ? teamIds.Value : null, body.Has("lead_token"), names ? lead.Value : null));
    }

    private static async Task<IResult> WriteAsync(NpgsqlDataSource source, TimeProvider clock, int groupId, Sent sent, int operatorId, int[] genders, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        await GroupStore.LockAsync(tx, ct);
        var (group, closedOrMissing) = await GroupStore.OpenAsync(tx, groupId, genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        if (sent.TeamIds is not null && await GroupStore.RefuseTeamsAsync(tx, sent.TeamIds, group!.Gender, ct) is { } badTeams)
        {
            return badTeams.ToResult();
        }

        // The new rows below share-lock their teams' rows. Those are taken first, lowest id first, because a team write holds its team's row while it waits for a member's lock.
        if (sent.TeamIds is not null)
        {
            await LockTeamsAsync(tx, group!.Id, sent.TeamIds, ct);
        }

        // Before any write, so that the member's lock is taken while no row of the group is held.
        if (sent.LeadToken is int chosen && chosen != await LeadAsync(tx, group!.Id, ct))
        {
            await MemberLock.TakeAsync(tx, chosen, ct);
            if (!await TeamPeople.ExistsAsync(tx, chosen, ct))
            {
                return Problem.Detail(StatusCodes.Status404NotFound, TeamPeople.NotFound);
            }
        }

        if (sent.Name is not null && !string.Equals(sent.Name, group!.Name, StringComparison.Ordinal))
        {
            await tx.ExecuteAsync($"update access.team_groups set name = {sent.Name} where id = {group.Id}", ct);
            await GroupStore.RecordAsync(tx, clock, new GroupFact(group.Id, "renamed", operatorId), group.Name, sent.Name, ct);
        }

        if (sent.TeamIds is not null)
        {
            await SetTeamsAsync(tx, clock, group!.Id, sent.TeamIds, operatorId, ct);
        }

        if (sent.HasLead)
        {
            await SetLeadAsync(tx, clock, group!.Id, sent.LeadToken, operatorId, ct);
        }

        return await GroupStore.CommitAsync(tx, group!.Id, genders, ct);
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
