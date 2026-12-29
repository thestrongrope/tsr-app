using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.CompetitionRulesPage;

// Slice: GET /competitions/{id}/rules -> the rules of one quiz with its values filled in (domain/CompetitionRules.cs). Public: signed out too. A quiz in testing is shown to quiz admins only; anyone else gets the 404 of an unknown quiz.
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
        var admin = await CompetitionStanding.IsQuizAdminAsync(permissions, context.GetCaller(), ct);
        await using var tx = await source.BeginAsync(ct);
        var quiz = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionStanding.VisibleAsync(tx, number, admin, ct) : null;
        if (quiz is null)
        {
            return Refusals.QuizNotFound();
        }

        var first = quiz.Episodes.Count > 0 ? quiz.Episodes[0] : null;
        var rules = CompetitionRules.Build(quiz.Settings, first?.StartsAt, first?.QuestionCount ?? 0) with { BannerUrl = quiz.BannerUrl };
        return Results.Json(rules, AssessmentJson.Competitions.RulesBody);
    }
}
