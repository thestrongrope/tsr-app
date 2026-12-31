using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeams;

// Slice: GET /admin/teams -> {genders, teams, groups}: the genders the caller reaches, their present teams with members and their present groups with teams and people, by gender, name, id. Sign-in (401), teams:manage (403). Contract: spec/api.yaml.

internal static class AdminTeamsSlice
{
    internal sealed record TeamsAnswer(IReadOnlyList<int> Genders, IReadOnlyList<TeamView> Teams, IReadOnlyList<GroupView> Groups);

    public static IEndpointRouteBuilder MapAdminTeams(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/teams", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        await using var read = await source.BeginAsync(ct);
        var teams = await TeamStore.ViewsAsync(read, genders!, null, ct);
        var groups = await GroupStore.ViewsAsync(read, genders!, null, null, ct);
        return Results.Json(new TeamsAnswer(genders!, teams, groups), AccessJson.Answers.TeamsAnswer);
    }
}
