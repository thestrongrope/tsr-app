using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamCreate;

// Slice: POST /admin/teams {name, gender} -> {team}. Sign-in (401), teams:manage (403), the body (422), the gender in the reach (403), then the insert. Change "created" and event access.team_changed. Contract: spec/api.yaml.

internal static class AdminTeamCreateSlice
{
    public static IEndpointRouteBuilder MapAdminTeamCreate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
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

        var team = TeamWrites.ReadNew(body!);
        if (team.Failed)
        {
            return team.Refusal!.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var id = await TeamWrites.CreateAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), team.Value!, ct);
        return id.Failed ? id.Refusal!.ToResult() : await TeamStore.CommitAsync(tx, id.Value, genders!, ct);
    }
}
