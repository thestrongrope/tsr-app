using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamClose;

// Slice: POST /admin/teams/{id}/close -> {closed: true}. Coming meetings are cancelled, every live membership ends, the team leaves every group and is closed, in one transaction: a "member_removed" change for each, then "closed".
// Sign-in (401), teams:manage (403), 404 outside the reach, 409 closed already. A closed team is not opened again. Contract: spec/api.yaml.

internal static class AdminTeamCloseSlice
{
    public static IEndpointRouteBuilder MapAdminTeamClose(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams/{id}/close", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        await GroupStore.LockAsync(tx, ct);
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        var operatorId = context.GetCaller()!.UserId;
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
        await tx.CommitAsync(ct);
        return Results.Json(new ClosedAnswer(true), AccessJson.Answers.ClosedAnswer);
    }
}
