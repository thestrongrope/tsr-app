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
    private const string AlreadyIn = "They are already in this team.";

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

        var token = TeamInput.Token(body!);
        var position = TeamInput.Position(body!);
        var invalid = token.Refusal ?? position.Refusal;
        if (invalid is not null)
        {
            return invalid.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        await MemberLock.TakeAsync(tx, token.Value, ct);
        if (!await TeamPeople.ExistsAsync(tx, token.Value, ct))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, TeamPeople.NotFound);
        }

        var operatorId = context.GetCaller()!.UserId;
        var added = await tx.ScalarAsync<int>(
            $"""
            insert into access.team_members (team_id, token, position, added_by, added_at)
            values ({team!.Id}, {token.Value}, {position.Value}, {operatorId}, {clock.GetUtcNow()})
            on conflict (team_id, token) where ended_at is null do nothing
            returning id
            """,
            ct);
        if (added is null)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, AlreadyIn);
        }

        await TeamStore.RecordAsync(tx, clock, new TeamChanged(team.Id, "member_added", token.Value, operatorId), null, position.Value, ct);
        return await TeamStore.CommitAsync(tx, team.Id, genders!, ct);
    }
}
