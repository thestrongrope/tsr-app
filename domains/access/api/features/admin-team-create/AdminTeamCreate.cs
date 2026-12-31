using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamCreate;

// Slice: POST /admin/teams {name, gender, parent_id?} -> {team}. Sign-in (401), teams:manage (403), the body (422), the gender in the reach (403), then in one transaction
// the parent (422) and the insert. Change "created" and event access.team_changed. Contract: spec/api.yaml.

internal static class AdminTeamCreateSlice
{
    private sealed record NewTeam(string Name, int Gender, int? ParentId);

    public static IEndpointRouteBuilder MapAdminTeamCreate(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/teams", HandleAsync).RequireMember(createsMember: true);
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
        var parent = TeamInput.Parent(body!);
        var invalid = name.Refusal ?? gender.Refusal ?? parent.Refusal;
        if (invalid is not null)
        {
            return invalid.ToResult();
        }

        if (!genders!.Contains(gender.Value))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, TeamGuard.NotThatSide);
        }

        var team = new NewTeam(name.Value!, gender.Value, parent.Value);
        return await InsertAsync(source, clock, team, context.GetCaller()!.UserId, genders!, ct);
    }

    private static async Task<IResult> InsertAsync(NpgsqlDataSource source, TimeProvider clock, NewTeam team, int operatorId, int[] genders, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        await TeamStore.LockTreeAsync(tx, ct);
        if (team.ParentId is int parentId && await TeamStore.RefuseParentAsync(tx, parentId, team.Gender, null, ct) is { } badParent)
        {
            return badParent.ToResult();
        }

        var id = await tx.ScalarAsync<int>(
            $"insert into access.teams (name, gender, parent_id, created_by, created_at) values ({team.Name}, {team.Gender}, {team.ParentId}, {operatorId}, {clock.GetUtcNow()}) returning id",
            ct);
        await TeamStore.RecordAsync(tx, clock, new TeamChanged(id!.Value, "created", null, operatorId), null, team.Name, ct);
        return await TeamStore.CommitAsync(tx, id.Value, genders, ct);
    }
}
