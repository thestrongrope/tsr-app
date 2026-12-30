using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.CompetitionPictures;

// Slice: GET /competitions/{id}/pictures/{slot}/{key} and GET /competition-themes/{id}/pictures/{slot}/{key} -> the picture's bytes. Public, with no sign-in, so that a phone and a browser show it
// the same way: the key is new and unguessable for each upload, and only those who may read the quiz or the theme are told it. So it is cached for a year; an old or wrong key is 404.
// Contract: spec/api.yaml.

internal static class CompetitionPicturesSlice
{
    public static IEndpointRouteBuilder MapCompetitionPictures(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/competitions/{id}/pictures/{slot}/{key}", ReadAsync);
        routes.MapGet("/competition-themes/{id}/pictures/{slot}/{key}", ReadThemeAsync);
        return routes;
    }

    private static async Task<IResult> ReadAsync(string id, string slot, string key, HttpContext context, NpgsqlDataSource source, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var picture = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionPictureStore.FindAsync(tx, number, slot, key, ct) : null;
        return picture is null ? Refusals.QuizNotFound() : PictureUpload.Serve(context, picture);
    }

    private static async Task<IResult> ReadThemeAsync(string id, string slot, string key, HttpContext context, NpgsqlDataSource source, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var picture = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionThemeStore.FindPictureAsync(tx, number, slot, key, ct) : null;
        return picture is null ? CompetitionThemeStore.NotFound() : PictureUpload.Serve(context, picture);
    }
}
