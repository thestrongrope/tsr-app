using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamPerson;

// Slice: GET /admin/teams/people/{token} -> {person, history}: the person as the search shows them, and all their memberships on the caller's sides, present first, then the newest ended.
// Sign-in (401), teams:manage (403), 404 "Member not found". Contract: spec/api.yaml.

internal static class AdminTeamPersonSlice
{
    private const int MaxHistory = 500;

    internal sealed record PersonAnswer(Person Person, IReadOnlyList<Membership> History);

    internal sealed record Membership(
        [property: JsonPropertyName("team_id")] int TeamId,
        [property: JsonPropertyName("team_name")] string TeamName,
        int Gender,
        string Position,
        [property: JsonPropertyName("added_at")] DateTimeOffset AddedAt,
        [property: JsonPropertyName("ended_at")] DateTimeOffset? EndedAt,
        [property: JsonPropertyName("team_closed")] bool TeamClosed);

    public static IEndpointRouteBuilder MapAdminTeamPerson(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/teams/people/{token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        await using var read = await source.BeginAsync(ct);
        var person = await TeamPeople.FindAsync(read, AdminMembers.TokenOf(token), genders!, ct);
        if (person is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, TeamPeople.NotFound);
        }

        var history = await HistoryAsync(read, person.Token, genders!, ct);
        return Results.Json(new PersonAnswer(person, history), AccessJson.Answers.PersonAnswer);
    }

    private static async Task<IReadOnlyList<Membership>> HistoryAsync(DbTx tx, int token, int[] genders, CancellationToken ct) =>
        await tx.ListAsync(
            $"""
            select t.id as "TeamId", t.name as "TeamName", t.gender as "Gender", m.position::text as "Position", m.added_at as "AddedAt", m.ended_at as "EndedAt",
                   t.closed_at is not null as "TeamClosed"
            from access.team_members m
            join access.teams t on t.id = m.team_id
            where m.token = {token} and t.gender = any({genders})
            order by (m.ended_at is not null), m.ended_at desc, m.added_at desc, m.id desc
            limit {MaxHistory}
            """,
            row => new Membership(
                row.Int("TeamId"), row.Text("TeamName"), row.Int("Gender"), row.Text("Position"), row.Instant("AddedAt"), row.InstantOrNull("EndedAt"), row.Bool("TeamClosed")),
            ct);
}
