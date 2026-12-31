using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamStandInRemove;

// Slice: POST /admin/teams/{id}/members/{token}/stand-in/remove -> {team}; {token} is the coordinator. Sign-in (401), teams:manage (403), 404 outside the reach, 409 closed,
// 404 not in the team, 422 not a coordinator, 404 "They have no stand-in.". Contract: spec/api.yaml.

internal static class AdminTeamStandInRemoveSlice
{
    private const string NoStandIn = "They have no stand-in.";

    public static IEndpointRouteBuilder MapAdminTeamStandInRemove(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams/{id}/members/{token}/stand-in/remove", HandleAsync).RequireMember(createsMember: true);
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

        var coordinator = AdminMembers.TokenOf(token);
        if (await StandInStore.RefuseCoordinatorAsync(tx, team!.Id, coordinator, ct) is { } refused)
        {
            return refused.ToResult();
        }

        return await StandInStore.EndAsync(tx, clock, team.Id, coordinator, null, context.GetCaller()!.UserId, ct) == 0
            ? Problem.Detail(StatusCodes.Status404NotFound, NoStandIn)
            : await TeamStore.CommitAsync(tx, team.Id, genders!, ct);
    }
}
