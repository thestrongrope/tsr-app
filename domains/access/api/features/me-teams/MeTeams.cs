using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeTeams;

// Slice: GET /me/teams -> {teams, groups} (domain/MyTeams.cs): the caller's present teams and groups. Sign-in (401); no permission: a member reads their own only. Contract: spec/api.yaml.

internal static class MeTeamsSlice
{
    public static IEndpointRouteBuilder MapMeTeams(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/me/teams", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        await using var read = await source.BeginAsync(ct);
        return Results.Json(await Domain.MyTeams.LoadAsync(read, caller.Token, ct), AccessJson.Answers.MyTeamsAnswer);
    }
}
