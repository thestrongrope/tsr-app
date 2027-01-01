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

        var edit = GroupWrites.ReadEdit(body!);
        if (edit.Failed)
        {
            return edit.Refusal!.ToResult();
        }

        var groupId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        var refused = await GroupWrites.ChangeAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), groupId, edit.Value!, ct);
        return refused is not null ? refused.ToResult() : await GroupStore.CommitAsync(tx, groupId, genders!, ct);
    }
}
