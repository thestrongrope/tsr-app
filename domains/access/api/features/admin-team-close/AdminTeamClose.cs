using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamClose;

// Slice: POST /admin/teams/{id}/close -> {closed: true}. Coming meetings are cancelled, every live membership ends, the team leaves every group and is closed, in one transaction: a "member_removed" change for each, then "closed".
// Sign-in (401), teams:manage (403), 404 outside the reach, 409 closed already. A closed team is not opened again. Contract: spec/api.yaml.

internal static class AdminTeamCloseSlice
{
    public static IEndpointRouteBuilder MapAdminTeamClose(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams/{id}/close", HandleAsync).RequireMember(createsMember: true);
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
        var refused = await TeamWrites.CloseAsync(tx, clock, new TeamActor(context.GetCaller()!.UserId, genders!), AdminMembers.IdOf(id), ct);
        if (refused is not null)
        {
            return refused.ToResult();
        }

        await tx.CommitAsync(ct);
        return Results.Json(new ClosedAnswer(true), AccessJson.Answers.ClosedAnswer);
    }
}
