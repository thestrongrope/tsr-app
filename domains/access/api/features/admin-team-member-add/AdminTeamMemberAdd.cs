using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamMemberAdd;

// Slice: POST /admin/teams/{id}/members {token, position} -> {team}. Sign-in (401), teams:manage (403), the body (422; token 0 is the shared guest number), then in one transaction: the team's row,
// 404 outside the reach, 409 closed, the member's lock (class 6001, so the extra-student link and account deletion cannot overlap), 404 "Member not found", 409 already in it. Contract: spec/api.yaml.

internal static class AdminTeamMemberAddSlice
{
    public static IEndpointRouteBuilder MapAdminTeamMemberAdd(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams/{id}/members", HandleAsync).RequireMember(createsMember: true);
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

        var member = TeamWrites.ReadMember(body!);
        if (member.Failed)
        {
            return member.Refusal!.ToResult();
        }

        var teamId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        var refused = await TeamWrites.AddMemberAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), teamId, member.Value!, ct);
        return refused is not null ? refused.ToResult() : await TeamStore.CommitAsync(tx, teamId, genders!, ct);
    }
}
