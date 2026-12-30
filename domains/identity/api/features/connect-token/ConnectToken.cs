using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using Npgsql;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectToken;

// Slice: POST /oauth/token, a form: a code (with its PKCE verifier) or a renewal key for a new pair of keys. Public clients only: the app names itself, there is
// no secret. Answers are RFC 6749's, always Cache-Control: no-store. 404 while the connector is off; 60 a minute an address. A code is used once; a renewal key
// changes on each use, unless the app keeps one (Gemini); a code or an old renewal key sent again ends the connection. Keys are never logged.

internal static class ConnectTokenSlice
{
    private const int PerMinute = 60;
    private const int MaxFormBytes = 8 * 1024;

    private static readonly string[] Single = ["grant_type", "client_id", "code", "code_verifier", "redirect_uri", "refresh_token", "resource"];

    public static IEndpointRouteBuilder MapConnectToken(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/oauth/token", HandleAsync);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, ConnectorSettings settings, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        if (Connector.Off(context) is { } off)
        {
            return off;
        }

        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
        if (!Connector.Allow(context, "connect_token", PerMinute))
        {
            return Refuse("slow_down", StatusCodes.Status429TooManyRequests);
        }

        var form = await ReadFormAsync(context.Request, ct);
        if (form is null || Single.Any(name => Field(form, name, out var values) && values.Count > 1))
        {
            return Refuse("invalid_request");
        }

        var grant = Value(form, "grant_type");
        if (grant is not ("authorization_code" or "refresh_token"))
        {
            return Refuse(grant.Length == 0 ? "invalid_request" : "unsupported_grant_type");
        }

        var app = ConnectedApps.ByClientId(Value(form, "client_id"));
        if (app is null)
        {
            return Refuse("invalid_client");
        }

        var resource = Value(form, "resource");
        if (resource.Length > 0 && resource != settings.Resource)
        {
            return Refuse("invalid_target");
        }

        return await ExchangeAsync(source, form, grant, app, clock.GetUtcNow(), ct);
    }

    private static async Task<IResult> ExchangeAsync(
        NpgsqlDataSource source, Dictionary<string, StringValues> form, string grant, ConnectedApp app, DateTimeOffset now, CancellationToken ct)
    {
        var byCode = grant == "authorization_code";
        var key = Value(form, byCode ? "code" : "refresh_token");
        var redirect = Value(form, "redirect_uri");
        var challenge = byCode ? ConnectorKeys.Challenge(Value(form, "code_verifier")) : null;
        // The database takes no NUL byte in text.
        if (!ConnectorKeys.IsKey(key) || (byCode && challenge is null) || redirect.Contains('\0'))
        {
            return Refuse("invalid_grant");
        }

        var access = ConnectorKeys.New();
        // An app that keeps its renewal key gets the same one back, and its life starts again.
        var renewal = byCode || !app.KeepsRenewalKey ? ConnectorKeys.New() : null;
        await using (var tx = await source.BeginAsync(ct))
        {
            var connection = byCode
                ? await AppConnections.ConsumeCodeAsync(tx, key, app.Name, redirect, challenge!, now, ct)
                : await AppConnections.ConsumeRenewalAsync(tx, key, app.Name, app.KeepsRenewalKey, now, ct);
            if (connection is int id)
            {
                await AppConnections.AddKeysAsync(tx, id, access, renewal, now, ct);
                await tx.CommitAsync(ct);
                return Results.Json(
                    new ConnectorAnswers.Keys(access, "Bearer", (int)AppConnections.AccessLife.TotalSeconds, renewal ?? key, Connector.Scope),
                    IdentityJson.Answers.Keys);
            }
        }

        // The transaction is closed first: one connection at a time.
        await AppConnections.EndIfReusedAsync(source, key, now, ct);
        return Refuse("invalid_grant");
    }

    // Null when it is not a form, or longer than any real one.
    private static async Task<Dictionary<string, StringValues>?> ReadFormAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentType?.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        var buffer = new byte[MaxFormBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        return length > MaxFormBytes ? null : QueryHelpers.ParseQuery(System.Text.Encoding.UTF8.GetString(buffer, 0, length));
    }

    private static bool Field(Dictionary<string, StringValues> form, string name, out StringValues values) => form.TryGetValue(name, out values);

    private static string Value(Dictionary<string, StringValues> form, string name) => Field(form, name, out var values) ? values.ToString() : string.Empty;

    private static IResult Refuse(string error, int status = StatusCodes.Status400BadRequest) =>
        Results.Json(new ConnectorAnswers.Refused(error), IdentityJson.Answers.Refused, statusCode: status);
}
