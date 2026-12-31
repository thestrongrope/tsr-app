using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamMemberRemove;

// Slice: POST /admin/teams/{id}/members/{token}/remove -> {team}. The membership ends (when, and by whom), and with it any standing in by or for them; the row stays. Sign-in (401), teams:manage (403), 404 outside the reach,
// 409 closed, 404 "They are not in this team". Contract: spec/api.yaml.

internal static class AdminTeamMemberRemoveSlice
{
    public static IEndpointRouteBuilder MapAdminTeamMemberRemove(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams/{id}/members/{token}/remove", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        var member = AdminMembers.TokenOf(token);
        var operatorId = context.GetCaller()!.UserId;
        var ended = await tx.ListAsync(
            $"""
            update access.team_members set ended_at = {clock.GetUtcNow()}, ended_by = {operatorId}
            where team_id = {team!.Id} and token = {member} and ended_at is null
            returning position::text as "Position"
            """,
            row => row.Text("Position"),
            ct);
        if (ended.Count == 0)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, TeamStore.NotInTeam);
        }

        await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "member_removed", member, operatorId), ended[0], null, ct);
        await StandInStore.EndAsync(tx, clock, team.Id, member, member, operatorId, ct);
        return await TeamStore.CommitAsync(tx, team.Id, genders!, ct);
    }
}
