using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeTeamStandInRemove;

// Slice: POST /me/teams/{id}/stand-in/remove -> what GET /me/teams answers: a coordinator ends their own stand-in. Sign-in (401), 404 "Team not found" (unknown, closed, or not theirs),
// 403 not a coordinator, 404 "You have no stand-in in this team.". Contract: spec/api.yaml.

internal static class MeTeamStandInRemoveSlice
{
    private const string NoStandIn = "You have no stand-in in this team.";

    public static IEndpointRouteBuilder MapMeTeamStandInRemove(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/me/teams/{id}/stand-in/remove", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var teamId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        if (await OwnTeam.RefuseAsync(tx, teamId, caller.Token, ct) is { } gate)
        {
            return gate.ToResult();
        }

        if (await StandInStore.EndAsync(tx, clock, teamId, caller.Token, null, caller.UserId, ct) == 0)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, NoStandIn);
        }

        var answer = await Domain.MyTeams.LoadAsync(tx, caller.Token, ct);
        await tx.CommitAsync(ct);
        return Results.Json(answer, AccessJson.Answers.MyTeamsAnswer);
    }
}
