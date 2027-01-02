using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.CompetitionRulesPage;

// Slice: GET /competitions/{id}/rules -> the rules of one quiz with its values filled in (domain/CompetitionRules.cs). Public: signed out too. A quiz in testing is shown to quiz admins and the members invited to it; anyone else gets the 404 of an unknown quiz.
// Contract: spec/api.yaml.

internal static class CompetitionRulesSlice
{
    public static IEndpointRouteBuilder MapCompetitionRules(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/competitions/{id}/rules", ReadAsync).RequireMember(optional: true);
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

        var rules = CompetitionRules.Build(quiz.Settings, quiz.Episodes) with { BannerUrl = quiz.BannerUrl };
        return Results.Json(rules, AssessmentJson.Competitions.RulesBody);
    }
}
