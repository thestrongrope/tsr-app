using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.CompetitionBannerPicture;

// Slice: GET /competitions/{id}/banner/{key} -> the banner's bytes. Public, with no sign-in, so that a phone and a browser show it the same way: the key is new and unguessable for each upload,
// and only those who may read the quiz are told it (domain/CompetitionBannerStore.cs). So it is cached for a year; an old or wrong key is 404. Contract: spec/api.yaml.

internal static class CompetitionBannerSlice
{
    public static IEndpointRouteBuilder MapCompetitionBanner(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/competitions/{id}/banner/{key}", ReadAsync);
        return routes;
    }

    private static async Task<IResult> ReadAsync(string id, string key, HttpContext context, NpgsqlDataSource source, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var banner = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionBannerStore.FindAsync(tx, number, key, ct) : null;
        if (banner is null)
        {
            return Refusals.QuizNotFound();
        }

        context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Bytes(banner.Image, banner.ContentType);
    }
}
