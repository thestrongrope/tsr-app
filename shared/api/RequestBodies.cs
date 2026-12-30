using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Http;

namespace Tsr.Shared.Api;

/// <summary>
/// PHP's <c>api_body()</c> for the write slices: the JSON object of the request (an empty body is an empty object; anything else that is not an object is 422 "Invalid JSON body"). A body over a megabyte is
/// refused with 413 (PHP has no limit of its own; the web server's applies).
/// </summary>
public static class RequestBodies
{
    public const int MaxBytes = 1024 * 1024;

    public static async Task<(JsonBody? Body, IResult? Refusal)> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        var bytes = await ReadBytesAsync(request, MaxBytes, ct);
        if (bytes is null)
        {
            return (null, TooLarge());
        }

        var parsed = JsonBody.Parse(bytes);
        return parsed.IsSuccess ? (parsed.Value, null) : (null, Invalid(parsed.Error!));
    }

    /// <summary>The body as <typeparamref name="T"/>, read with its source-generated serializer: 413 over the limit, 422 when it is not that object, naming the place.</summary>
    public static async Task<(T? Body, IResult? Refusal)> ReadAsync<T>(HttpRequest request, JsonTypeInfo<T> type, CancellationToken ct)
        where T : class
    {
        var bytes = await ReadBytesAsync(request, MaxBytes, ct);
        if (bytes is null)
        {
            return (null, TooLarge());
        }

        try
        {
            var body = JsonSerializer.Deserialize(bytes, type);
            return body is null ? (null, Invalid(InvalidJson)) : (body, null);
        }
        catch (JsonException e)
        {
            return (null, Invalid(e.Path is null or "$" ? InvalidJson : $"{InvalidJson} at {e.Path}"));
        }
    }

    private const string InvalidJson = "Invalid JSON body";

    private static IResult Invalid(string detail) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, detail);

    private static IResult TooLarge() => Problem.Detail(StatusCodes.Status413PayloadTooLarge, "Request body too large");

    /// <summary>The whole body, or null when it is over <paramref name="max"/> bytes; no more than that is held.</summary>
    public static async Task<byte[]?> ReadBytesAsync(HttpRequest request, int max, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > max)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
