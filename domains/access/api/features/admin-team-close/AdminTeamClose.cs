using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamClose;

// Slice: POST /admin/teams/{id}/close -> {closed: true}. Every live membership ends and the team is closed, in one transaction: a "member_removed" change for each, then "closed".
// Sign-in (401), teams:manage (403), 404 outside the reach, 409 closed already. A closed team is not opened again. Teams below it stay, shown without a parent. Contract: spec/api.yaml.

internal static class AdminTeamCloseSlice
{
    internal sealed record ClosedAnswer(bool Closed);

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
        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, AdminMembers.IdOf(id), genders!, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        var operatorId = context.GetCaller()!.UserId;
        var now = clock.GetUtcNow();
        var ended = await tx.ListAsync(
            $"""
            update access.team_members set ended_at = {now}, ended_by = {operatorId}
            where team_id = {team!.Id} and ended_at is null
            returning token as "Token", position::text as "Position"
            """,
            row => (Token: row.Int("Token"), Position: row.Text("Position")),
            ct);
        foreach (var (token, position) in ended)
        {
            await TeamStore.RecordAsync(tx, clock, new TeamChanged(team.Id, "member_removed", token, operatorId), position, null, ct);
        }

        await tx.ExecuteAsync($"update access.teams set closed_at = {now}, closed_by = {operatorId} where id = {team.Id}", ct);
        await TeamStore.RecordAsync(tx, clock, new TeamChanged(team.Id, "closed", null, operatorId), null, null, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new ClosedAnswer(true), AccessJson.Answers.ClosedAnswer);
    }
}
