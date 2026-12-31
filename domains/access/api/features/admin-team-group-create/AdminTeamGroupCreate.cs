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
    private sealed record NewGroup(string Name, int Gender, int[] TeamIds);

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

        var name = TeamInput.Name(body!);
        var gender = TeamInput.Gender(body!);
        var teamIds = body!.Has("team_ids") ? TeamInput.TeamIds(body) : Outcome<int[]>.Ok([]);
        var invalid = name.Refusal ?? gender.Refusal ?? teamIds.Refusal;
        if (invalid is not null)
        {
            return invalid.ToResult();
        }

        if (!genders!.Contains(gender.Value))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, TeamGuard.NotThatSide);
        }

        var group = new NewGroup(name.Value!, gender.Value, teamIds.Value!);
        return await InsertAsync(source, clock, group, context.GetCaller()!.UserId, genders!, ct);
    }

    private static async Task<IResult> InsertAsync(NpgsqlDataSource source, TimeProvider clock, NewGroup group, int operatorId, int[] genders, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        await GroupStore.LockAsync(tx, ct);
        if (await GroupStore.RefuseTeamsAsync(tx, group.TeamIds, group.Gender, ct) is { } badTeams)
        {
            return badTeams.ToResult();
        }

        var id = await tx.ScalarAsync<int>(
            $"insert into access.team_groups (name, gender, created_by, created_at) values ({group.Name}, {group.Gender}, {operatorId}, {clock.GetUtcNow()}) returning id",
            ct);
        await GroupStore.RecordAsync(tx, clock, new GroupFact(id!.Value, "created", operatorId), null, group.Name, ct);
        foreach (var teamId in group.TeamIds)
        {
            await GroupStore.AddTeamAsync(tx, clock, id.Value, teamId, operatorId, ct);
        }

        return await GroupStore.CommitAsync(tx, id.Value, genders, ct);
    }
}
