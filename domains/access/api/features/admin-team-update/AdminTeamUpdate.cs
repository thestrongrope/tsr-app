using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamUpdate;

// Slice: PATCH /admin/teams/{id} {name?, gender?} -> {team}; an absent field is unchanged, neither is 422. Sign-in (401), teams:manage (403), the body (422), then in one transaction:
// the groups' lock (when a gender is sent), the team's row, 404 outside the reach, 409 closed; a gender change needs the new side in the reach (403), a team that never had a member (409)
// and no group (422). One change and one event per changed fact; nothing changed writes none. Contract: spec/api.yaml.

internal static class AdminTeamUpdateSlice
{
    public static IEndpointRouteBuilder MapAdminTeamUpdate(this IEndpointRouteBuilder routes)
    {
        routes.MapPatch("/admin/teams/{id}", HandleAsync).RequireMember(createsMember: true);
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

        var edit = TeamWrites.ReadEdit(body!);
        if (edit.Failed)
        {
            return edit.Refusal!.ToResult();
        }

        var teamId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        var refused = await TeamWrites.ChangeAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), teamId, edit.Value!, ct);
        return refused is not null ? refused.ToResult() : await TeamStore.CommitAsync(tx, teamId, genders!, ct);
    }
}
