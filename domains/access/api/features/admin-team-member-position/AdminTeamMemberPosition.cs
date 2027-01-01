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

        var teamId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        var refused = await TeamWrites.ChangePositionAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), teamId, AdminMembers.TokenOf(token), position.Value!, ct);
        return refused is not null ? refused.ToResult() : await TeamStore.CommitAsync(tx, teamId, genders!, ct);
    }
}
