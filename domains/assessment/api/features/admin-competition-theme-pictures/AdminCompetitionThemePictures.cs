using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionThemePictures;

// Slice: PUT /admin/competition-themes/{id}/pictures/{slot} (banner or frame; the body is the picture's bytes) -> put or replace it; DELETE the same -> remove it. Both answer {url}. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403) before the body is read, the slot (404), the body (413, 422), the theme (404). The theme's version stays. One transaction with the theme row locked. No event: nothing reads a theme.

internal static class AdminCompetitionThemePicturesSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionThemePictures(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/admin/competition-themes/{id}/pictures/{slot}", SaveAsync).RequireMember(createsMember: true);
        routes.MapDelete("/admin/competition-themes/{id}/pictures/{slot}", RemoveAsync).RequireMember(createsMember: true);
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
            return CompetitionThemeStore.NotFound();
        }

        var (picture, bodyRefusal) = await PictureUpload.ReadAsync(context, name, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionThemeStore.LockAsync(tx, number, ct) is null)
        {
            return CompetitionThemeStore.NotFound();
        }

        var address = await CompetitionThemeStore.SavePictureAsync(tx, number, slot, picture!, caller!.Token, clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new PictureBody(address), AssessmentJson.Competitions.PictureBody);
    }

    private static async Task<IResult> RemoveAsync(string id, string slot, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (PictureSlot.Name(slot) is null || !int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionThemeStore.LockAsync(tx, number, ct) is null)
        {
            return CompetitionThemeStore.NotFound();
        }

        await CompetitionThemeStore.DeletePictureAsync(tx, number, slot, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new PictureBody(null), AssessmentJson.Competitions.PictureBody);
    }
}
