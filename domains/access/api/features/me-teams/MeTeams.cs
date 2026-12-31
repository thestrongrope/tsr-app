using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeTeams;

// Slice: GET /me/teams -> {teams}: the caller's present teams, their position, and the OTHER members' names and positions (no member number). Sign-in (401); no permission: a member
// reads their own teams only. A guest is in none. Contract: spec/api.yaml.

internal static class MeTeamsSlice
{
    internal sealed record MyTeamsAnswer(IReadOnlyList<MyTeam> Teams);

    internal sealed record MyTeam(int Id, string Name, int Gender, string Position, IReadOnlyList<Other> Members);

    internal sealed record Other(string Name, string Position);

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
        var mine = await read.ListAsync(
            $"""
            select t.id as "Id", t.name as "Name", t.gender as "Gender", m.position::text as "Position"
            from access.team_members m
            join access.teams t on t.id = m.team_id
            where m.token = {caller.Token} and m.token > 0 and m.ended_at is null and t.closed_at is null
            order by t.gender, t.name, t.id
            """,
            row => new MyTeam(row.Int("Id"), row.Text("Name"), row.Int("Gender"), row.Text("Position"), []),
            ct);
        var members = await TeamStore.MembersAsync(read, mine.Select(t => t.Id).ToArray(), ct);
        var teams = mine
            .Select(t => t with { Members = [.. members[t.Id].Where(m => m.Token != caller.Token).Select(m => new Other(m.Name, m.Position))] })
            .ToList();
        return Results.Json(new MyTeamsAnswer(teams), AccessJson.Answers.MyTeamsAnswer);
    }
}
