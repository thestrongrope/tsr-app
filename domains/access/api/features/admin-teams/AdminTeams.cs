using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeams;

// Slice: GET /admin/teams -> {genders, teams}: the genders the caller reaches and their present teams with members, by gender, name, id. Sign-in (401), teams:manage (403). Contract: spec/api.yaml.

internal static class AdminTeamsSlice
{
    internal sealed record TeamsAnswer(IReadOnlyList<int> Genders, IReadOnlyList<TeamView> Teams);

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
        return Results.Json(new TeamsAnswer(genders!, teams), AccessJson.Answers.TeamsAnswer);
    }
}
