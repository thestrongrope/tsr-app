using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionPictures;

// Slice: PUT /admin/competitions/{id}/pictures/{slot} (banner or frame; the body is the picture's bytes) -> put or replace it; DELETE the same -> remove it. Both answer {url}. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403) before the body is read, the slot (404), the body (413 over 2 MB, 422 no JPG or PNG or too many pixels), the quiz (404). The quiz's version stays: a picture is no part of
// what a save sends, so unsaved settings still save. One transaction with the quiz row locked. Event assessment.competition_changed {competitionId, action: banner_saved, frame_removed and so on}.

internal static class AdminCompetitionPicturesSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionPictures(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/admin/competitions/{id}/pictures/{slot}", SaveAsync).RequireMember(createsMember: true);
        routes.MapDelete("/admin/competitions/{id}/pictures/{slot}", RemoveAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> SaveAsync(
        string id, string slot, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (PictureSlot.Name(slot) is not { } name)
        {
            return Refusals.QuizNotFound();
        }

        var (picture, bodyRefusal) = await PictureUpload.ReadAsync(context, name, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var address = await CompetitionPictureStore.SaveAsync(tx, number, slot, picture!, caller!.Token, clock, ct);
        await CompetitionStore.EventAsync(tx, number, slot + "_saved", clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new PictureBody(address), AssessmentJson.Competitions.PictureBody);
    }

    private static async Task<IResult> RemoveAsync(
        string id, string slot, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (PictureSlot.Name(slot) is null || !int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        if (await CompetitionPictureStore.DeleteAsync(tx, number, slot, ct) > 0)
        {
            await CompetitionStore.EventAsync(tx, number, slot + "_removed", clock, ct);
        }

        await tx.CommitAsync(ct);
        return Results.Json(new PictureBody(null), AssessmentJson.Competitions.PictureBody);
    }
}
