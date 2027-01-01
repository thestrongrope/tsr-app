using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamGroupCreate;

// Slice: POST /admin/team-groups {name, gender, team_ids?} -> {group}. Sign-in (401), teams:manage (403), the body (422), the gender in the reach (403), then in one transaction:
// the groups' lock, the teams (422 unless each is a present team of the gender) and the inserts. Changes "created" and one "team_added" per team. Contract: spec/api.yaml.

internal static class AdminTeamGroupCreateSlice
{
    public static IEndpointRouteBuilder MapAdminTeamGroupCreate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/team-groups", HandleAsync).RequireMember(createsMember: true);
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

        var group = GroupWrites.ReadNew(body!);
        if (group.Failed)
        {
            return group.Refusal!.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var id = await GroupWrites.CreateAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), group.Value!, ct);
        return id.Failed ? id.Refusal!.ToResult() : await GroupStore.CommitAsync(tx, id.Value, genders!, ct);
    }
}
