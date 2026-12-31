using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamPeople;

// Slice: GET /admin/teams/people?q= -> {people: [Person]}: at most 20 members by name or member number, from two characters, of either gender; their present teams on the caller's
// sides only. Sign-in (401), teams:manage (403), a q with a NUL byte (422); only the first 100 characters of q count. Contract: spec/api.yaml.

internal static class AdminTeamPeopleSlice
{
    internal sealed record PeopleAnswer(IReadOnlyList<Person> People);

    public static IEndpointRouteBuilder MapAdminTeamPeople(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/teams/people", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        var (q, invalid) = ClassAccessInput.Query(AdminMembers.LastQuery(context.Request.Query));
        if (invalid is not null)
        {
            return invalid.ToResult();
        }

        await using var read = await source.BeginAsync(ct);
        var people = await TeamPeople.SearchAsync(read, q!, genders!, ct);
        return Results.Json(new PeopleAnswer(people), AccessJson.Answers.PeopleAnswer);
    }
}
