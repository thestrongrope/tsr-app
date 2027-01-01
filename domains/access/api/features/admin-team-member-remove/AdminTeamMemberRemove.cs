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

        var teamId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        var refused = await TeamWrites.RemoveMemberAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), teamId, AdminMembers.TokenOf(token), ct);
        return refused is not null ? refused.ToResult() : await TeamStore.CommitAsync(tx, teamId, genders!, ct);
    }
}
