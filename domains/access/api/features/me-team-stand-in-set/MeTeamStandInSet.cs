using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeTeamStandInSet;

// Slice: POST /me/teams/{id}/stand-in {member_id} -> what GET /me/teams answers: a coordinator chooses or changes their own stand-in. Sign-in (401), then in one transaction: 404 "Team not found"
// (unknown, closed, or not theirs), 403 not a coordinator, both members' locks, 422 for a member_id that names no present member of this team who is not a coordinator. Contract: spec/api.yaml.

internal static class MeTeamStandInSetSlice
{
    public static IEndpointRouteBuilder MapMeTeamStandInSet(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/me/teams/{id}/stand-in", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var teamId = AdminMembers.IdOf(id);
        await using var tx = await source.BeginAsync(ct);
        if (await OwnTeam.RefuseAsync(tx, teamId, caller.Token, ct) is { } gate)
        {
            return gate.ToResult();
        }

        var standIn = await TokenOfMemberAsync(tx, teamId, body!.Get("member_id"), ct);
        if (await StandInStore.SetAsync(tx, clock, teamId, caller.Token, standIn, caller.UserId, ct) is { } refused)
        {
            return refused.ToResult();
        }

        var answer = await Domain.MyTeams.LoadAsync(tx, caller.Token, ct);
        await tx.CommitAsync(ct);
        return Results.Json(answer, AccessJson.Answers.MyTeamsAnswer);
    }

    // 0 for anything that is not the id of a live membership of this team, so that one sentence answers all of them and nothing is said about another team's rows.
    private static async Task<int> TokenOfMemberAsync(DbTx tx, int teamId, JsonElement memberId, CancellationToken ct)
    {
        if (memberId.ValueKind != JsonValueKind.Number || !memberId.TryGetInt32(out var id))
        {
            return 0;
        }

        return await tx.ScalarAsync<int>($"select token from access.team_members where id = {id} and team_id = {teamId} and ended_at is null", ct) ?? 0;
    }
}
