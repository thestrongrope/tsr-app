using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionThemePick;

// Slice: POST /admin/competitions/{id}/theme {version, theme_id, replace} -> copy the theme into the quiz: its name (as the series), its rules text and both pictures, an empty part emptying the quiz's.
// theme_id null ("No theme") empties only the series. Answers the quiz as it reads. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the quiz (404), the version (409), the theme (404), a quiz that has a banner, winners frame or rules text without replace (409).
// One transaction with the quiz row locked and the theme shared. Event assessment.competition_changed {competitionId, action: theme_picked}.

internal static class AdminCompetitionThemePickSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionThemePick(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/competitions/{id}/theme", PickAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> PickAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.PickThemeInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (input!.Version is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "version is required");
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is not { } version)
        {
            return Refusals.QuizNotFound();
        }

        if (input.Version != version)
        {
            return CompetitionStore.Changed();
        }

        var quiz = (await CompetitionStore.FindAsync(tx, number, ct))!;
        if (input.ThemeId is { } themeId)
        {
            if (await CompetitionThemeStore.ShareAsync(tx, themeId, ct) is null)
            {
                return CompetitionThemeStore.NotFound();
            }

            if (!input.Replace && (quiz.BannerUrl is not null || quiz.FrameUrl is not null || quiz.Settings.RulesText.Length > 0))
            {
                return Problem.Detail(StatusCodes.Status409Conflict, "This quiz already has a banner, winners frame or rules text. Confirm that they are replaced.");
            }

            var theme = (await CompetitionThemeStore.FindAsync(tx, themeId, ct))!;
            await CompetitionStore.SetThemeAsync(tx, number, theme.Name, theme.RulesText, caller!.Token, clock, ct);
            await CompetitionPictureStore.TakeFromThemeAsync(tx, themeId, number, caller.Token, clock, ct);
        }
        else
        {
            await CompetitionStore.SetThemeAsync(tx, number, string.Empty, quiz.Settings.RulesText, caller!.Token, clock, ct);
        }

        await CompetitionStore.EventAsync(tx, number, "theme_picked", clock, ct);
        var picked = await CompetitionStore.FindAsync(tx, number, ct);
        await tx.CommitAsync(ct);
        return Results.Json(CompetitionBody.From(picked!), AssessmentJson.Competitions.CompetitionBody);
    }
}
