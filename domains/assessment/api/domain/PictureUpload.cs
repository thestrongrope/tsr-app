using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>A picture as it is served.</summary>
internal sealed record Picture(string ContentType, byte[] Image);

/// <summary>What the upload and the serving of a quiz's and a theme's pictures share.</summary>
internal static class PictureUpload
{
    /// <summary>The body as a picture of the slot named <paramref name="name"/>, or the refusal (413, 422).</summary>
    public static async Task<(Picture? Picture, IResult? Refusal)> ReadAsync(HttpContext context, string name, CancellationToken ct)
    {
        // The server's own cap (hosts/api) is exactly 2 MB, which would cut a body just over it off without our sentence. A much larger one is still cut off by it.
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = 2L * PictureImage.MaxBytes;
        }

        var image = await RequestBodies.ReadBytesAsync(context.Request, PictureImage.MaxBytes, ct);
        if (image is null)
        {
            return (null, Problem.Detail(StatusCodes.Status413PayloadTooLarge, PictureImage.TooLarge(name)));
        }

        var type = PictureImage.ContentType(image, name);
        return type.IsSuccess ? (new Picture(type.Value!, image), null) : (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, type.Error!));
    }

    /// <summary>A new unguessable key, which is what makes a picture's public address safe to cache for long.</summary>
    public static string NewKey() => RandomNumberGenerator.GetHexString(32, lowercase: true);

    /// <summary>The bytes, cached for a year: the address is never used for another picture.</summary>
    public static IResult Serve(HttpContext context, Picture picture)
    {
        context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.Bytes(picture.Image, picture.ContentType);
    }
}
