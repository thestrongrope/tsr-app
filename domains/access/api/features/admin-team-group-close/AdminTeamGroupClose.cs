using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamGroupClose;

// Slice: POST /admin/team-groups/{id}/close -> {closed: true}. Its coming meetings are cancelled, the group lets its teams go and is closed, in one transaction, with one change "closed"; the teams stand
// unchanged. Sign-in (401), teams:manage (403), 404 outside the reach, 409 closed already. A closed group is not opened again. Contract: spec/api.yaml.

internal static class AdminTeamGroupCloseSlice
{
    public static IEndpointRouteBuilder MapAdminTeamGroupClose(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/team-groups/{id}/close", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var refused = await GroupWrites.CloseAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), AdminMembers.IdOf(id), ct);
        if (refused is not null)
        {
            return refused.ToResult();
        }

        await tx.CommitAsync(ct);
        return Results.Json(new ClosedAnswer(true), AccessJson.Answers.ClosedAnswer);
    }
}
