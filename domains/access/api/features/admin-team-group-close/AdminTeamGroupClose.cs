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
        await GroupStore.LockAsync(tx, ct);
        var (group, closedOrMissing) = await GroupStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        var operatorId = context.GetCaller()!.UserId;
        var now = clock.GetUtcNow();
        await MeetingStore.CancelComingAsync(tx, clock, null, group!.Id, "The group was closed.", operatorId, ct);
        await tx.ExecuteAsync($"update access.team_group_teams set ended_at = {now}, ended_by = {operatorId} where group_id = {group!.Id} and ended_at is null", ct);
        await tx.ExecuteAsync($"update access.team_groups set closed_at = {now}, closed_by = {operatorId} where id = {group.Id}", ct);
        await GroupStore.RecordAsync(tx, clock, new GroupFact(group.Id, "closed", operatorId), null, null, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new ClosedAnswer(true), AccessJson.Answers.ClosedAnswer);
    }
}
