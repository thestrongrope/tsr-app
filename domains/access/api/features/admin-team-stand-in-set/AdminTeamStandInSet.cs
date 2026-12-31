using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamStandInSet;

// Slice: POST /admin/teams/{id}/members/{token}/stand-in {token} -> {team}: choose or change a coordinator's stand-in; {token} in the path is the coordinator. Sign-in (401), teams:manage (403),
// then in one transaction: the team's row, 404 outside the reach, 409 closed, both members' locks, 404 the coordinator not in the team, 422 not a coordinator, 422 the chosen one. Contract: spec/api.yaml.

internal static class AdminTeamStandInSetSlice
{
    public static IEndpointRouteBuilder MapAdminTeamStandInSet(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams/{id}/members/{token}/stand-in", HandleAsync).RequireMember(createsMember: true);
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

        await using var tx = await source.BeginAsync(ct);
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        // A token that is no member number names nobody, and is refused after the coordinator's checks.
        var chosen = TeamInput.Token(body!);
        var standIn = chosen.Failed ? 0 : chosen.Value;
        var refused = await StandInStore.SetAsync(tx, clock, team!.Id, AdminMembers.TokenOf(token), standIn, context.GetCaller()!.UserId, ct);
        return refused is not null ? refused.ToResult() : await TeamStore.CommitAsync(tx, team.Id, genders!, ct);
    }
}
