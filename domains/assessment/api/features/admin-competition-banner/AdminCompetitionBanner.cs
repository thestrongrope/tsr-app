using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionBanner;

// Slice: PUT /admin/competitions/{id}/banner (the body is the picture's bytes) -> put or replace the banner; DELETE the same -> remove it. Both answer {banner_url}. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403) before the body is read, the body (413 over 2 MB, 422 no JPG or PNG or too many pixels), the quiz (404). The quiz's version stays: the banner is no part of what a save
// sends, so unsaved settings still save. One transaction with the quiz row locked. Event assessment.competition_changed {competitionId, action: banner_saved or banner_removed}.

internal static class AdminCompetitionBannerSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionBanner(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/admin/competitions/{id}/banner", SaveAsync).RequireMember(createsMember: true);
        routes.MapDelete("/admin/competitions/{id}/banner", RemoveAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> SaveAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (image, contentType, bodyRefusal) = await ReadPictureAsync(context, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var address = await CompetitionBannerStore.SaveAsync(tx, number, contentType!, image!, caller!.Token, clock, ct);
        await CompetitionStore.EventAsync(tx, number, "banner_saved", clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new BannerBody(address), AssessmentJson.Competitions.BannerBody);
    }

    private static async Task<IResult> RemoveAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        if (await CompetitionBannerStore.DeleteAsync(tx, number, ct) > 0)
        {
            await CompetitionStore.EventAsync(tx, number, "banner_removed", clock, ct);
        }

        await tx.CommitAsync(ct);
        return Results.Json(new BannerBody(null), AssessmentJson.Competitions.BannerBody);
    }

    private static async Task<(byte[]? Image, string? ContentType, IResult? Refusal)> ReadPictureAsync(HttpContext context, CancellationToken ct)
    {
        // The server's own cap (hosts/api) is exactly 2 MB, which would cut a body just over it off without our sentence. A much larger one is still cut off by it.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = 2L * BannerImage.MaxBytes;
        }

        var image = await RequestBodies.ReadBytesAsync(context.Request, BannerImage.MaxBytes, ct);
        if (image is null)
        {
            return (null, null, Problem.Detail(StatusCodes.Status413PayloadTooLarge, BannerImage.TooLarge));
        }

        var type = BannerImage.ContentType(image);
        return type.IsSuccess ? (image, type.Value, null) : (null, null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, type.Error!));
    }
}
