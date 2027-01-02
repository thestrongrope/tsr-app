using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.CompetitionWinnersPublic;

// Slice: GET /competitions/{id}/winners -> the published winners of one quiz, by name and city (domain/CompetitionWinnersPage.cs); empty lists until something is published. Public: signed out too.
// A quiz in testing is shown to quiz admins and the members invited to it; anyone else gets the 404 of an unknown quiz. Contract: spec/api.yaml.

internal static class CompetitionWinnersSlice
{
    public static IEndpointRouteBuilder MapCompetitionWinners(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/competitions/{id}/winners", ReadAsync).RequireMember(optional: true);
        return routes;
    }

    private static async Task<IResult> ReadAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        var viewer = new Viewer(caller?.Token, await CompetitionStanding.IsQuizAdminAsync(permissions, caller, ct));
        await using var tx = await source.BeginAsync(ct);
        var quiz = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionStanding.VisibleAsync(tx, number, viewer, ct) : null;
        if (quiz is null)
        {
            return Refusals.QuizNotFound();
        }

        var page = CompetitionWinnersPage.Build(quiz, await CompetitionEntryStore.WinnersAsync(tx, quiz.Id, ct));
        return Results.Json(page, AssessmentJson.Competitions.WinnersBody);
    }
}
