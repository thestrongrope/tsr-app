using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamMemberPosition;

// Slice: PATCH /admin/teams/{id}/members/{token} {position} -> {team}. The live membership's position is updated and the change row keeps the old and the new one; the same position writes
// nothing. Sign-in (401), teams:manage (403), the body (422), 404 outside the reach, 409 closed, 404 "They are not in this team". Contract: spec/api.yaml.

internal static class AdminTeamMemberPositionSlice
{
    public static IEndpointRouteBuilder MapAdminTeamMemberPosition(this IEndpointRouteBuilder routes)
    {
        routes.MapPatch("/admin/teams/{id}/members/{token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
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

        var position = TeamInput.Position(body!);
        if (position.Failed)
        {
            return position.Refusal!.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        var member = AdminMembers.TokenOf(token);
        var held = await tx.ListAsync(
            $"""select position::text as "Position" from access.team_members where team_id = {team!.Id} and token = {member} and ended_at is null for update""",
            row => row.Text("Position"),
            ct);
        if (held.Count == 0)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, TeamStore.NotInTeam);
        }

        if (held[0] != position.Value)
        {
            var operatorId = context.GetCaller()!.UserId;
            await tx.ExecuteAsync($"update access.team_members set position = {position.Value} where team_id = {team.Id} and token = {member} and ended_at is null", ct);
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(team.Id, "position_changed", member, operatorId), held[0], position.Value, ct);
            // One who stops coordinating has no stand-in; one who becomes a coordinator stands in for nobody.
            await StandInStore.EndAsync(
                tx, clock, team.Id, held[0] == "coordinator" ? member : null, position.Value == "coordinator" ? member : null, operatorId, ct);
        }

        return await TeamStore.CommitAsync(tx, team.Id, genders!, ct);
    }
}
