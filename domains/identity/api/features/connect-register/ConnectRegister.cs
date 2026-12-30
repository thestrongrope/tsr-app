using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Tsr.Identity.Api.Domain;

namespace Tsr.Identity.Api.Features.ConnectRegister;

// Slice: POST /oauth/register, an AI app introduces itself (RFC 7591, REP-R145). Public; 404 while the connector is off; 20 a minute an address.
// The app is told its name on our list, by its return addresses; every copy of an app gets the same one (RFC 7591 3.2.1 allows it), so nothing is stored
// and nothing is opened by it. An address off the list is refused and logged (REP-R148). What the app calls itself is not read.

internal static partial class ConnectRegisterSlice
{
    private const int PerMinute = 20;
    private const int MaxBytes = 8 * 1024;

    public static IEndpointRouteBuilder MapConnectRegister(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/oauth/register", HandleAsync);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, ILoggerFactory loggers, CancellationToken ct)
    {
        if (Connector.Off(context) is { } off)
        {
            return off;
        }

        context.Response.Headers.CacheControl = "no-store";
        if (!Connector.Allow(context, "connect_register", PerMinute))
        {
            return Refuse("slow_down", StatusCodes.Status429TooManyRequests);
        }

        using var sent = await ReadAsync(context.Request, ct);
        if (sent?.RootElement.ValueKind != JsonValueKind.Object)
        {
            return Refuse("invalid_client_metadata");
        }

        var addresses = Addresses(sent.RootElement);
        var app = ConnectedApps.ByReturnAddresses(addresses);
        if (app is null)
        {
            LogRefused(loggers.CreateLogger("Tsr.Identity.Api.Connector"), ConnectorKeys.ForLog(string.Join(' ', addresses)));
            return Refuse("invalid_redirect_uri");
        }

        return Results.Json(
            new ConnectorAnswers.Registered(app.Name, addresses, "none", ["authorization_code", "refresh_token"], ["code"]),
            IdentityJson.Answers.Registered,
            statusCode: StatusCodes.Status201Created);
    }

    // Null when it is not JSON, or longer than any real one.
    private static async Task<JsonDocument?> ReadAsync(HttpRequest request, CancellationToken ct)
    {
        var buffer = new byte[MaxBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        if (length > MaxBytes)
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(buffer.AsMemory(0, length));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Empty when there is none, or one of them is no text.
    private static string[] Addresses(JsonElement sent)
    {
        if (!sent.TryGetProperty("redirect_uris", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        try
        {
            return [.. list.EnumerateArray().Select(address => address.GetString() ?? string.Empty)];
        }
        catch (InvalidOperationException)
        {
            // Not a string, or half of a surrogate pair.
            return [];
        }
    }

    private static IResult Refuse(string error, int status = StatusCodes.Status400BadRequest) =>
        Results.Json(new ConnectorAnswers.Refused(error), IdentityJson.Answers.Refused, statusCode: status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "connector.unlisted_address at=register address={Address}")]
    private static partial void LogRefused(ILogger logger, string address);
}
