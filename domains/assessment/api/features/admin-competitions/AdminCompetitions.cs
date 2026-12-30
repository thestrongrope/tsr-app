using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitions;

// Slice: GET /admin/competitions?page&pageSize -> the quizzes of our own, newest first; POST /admin/competitions {kind: grand|mega} -> a new quiz in testing with one episode, answered as it reads. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the kind (422), one transaction. Event assessment.competition_changed {competitionId, action: created}.

internal static class AdminCompetitionsSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitions(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/competitions", ListAsync).RequireMember(createsMember: true);
        routes.MapPost("/admin/competitions", CreateAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ListAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        return Results.Json(await CompetitionStore.ListAsync(tx, Paging.From(context), clock, ct), AssessmentJson.Competitions.CompetitionPage);
    }

    private static async Task<IResult> CreateAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.NewCompetitionInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (body!.Kind is not (Competition.Grand or Competition.Mega))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "kind must be grand or mega");
        }

        await using var tx = await source.BeginAsync(ct);
        var id = await CompetitionStore.InsertAsync(tx, Competition.New(body.Kind), 1, caller!.Token, clock, ct);
        await CompetitionStore.EventAsync(tx, id, "created", clock, ct);
        var created = await CompetitionStore.FindAsync(tx, id, ct);
        await tx.CommitAsync(ct);
        return Results.Json(CompetitionBody.From(created!), AssessmentJson.Competitions.CompetitionBody);
    }
}
