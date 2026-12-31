using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;
using Npgsql;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectToken;

// Slice: POST /oauth/token, a form: a code (with its PKCE verifier) or a renewal key for a new pair of keys. Public clients only: the app names itself, there is
// no secret. Answers are RFC 6749's, always Cache-Control: no-store. 404 while the connector is off; 60 a minute an address. A code is used once; a renewal key
// changes on each use, unless the app keeps one (Gemini); a code or an old renewal key sent again ends the connection. A refusal is logged; keys never are.

internal static partial class ConnectTokenSlice
{
    private const int PerMinute = 60;
    private const int MaxFormBytes = 8 * 1024;

    private static readonly string[] Single = ["grant_type", "client_id", "code", "code_verifier", "redirect_uri", "refresh_token", "resource"];

    private static readonly string[] Grants = ["authorization_code", "refresh_token"];

    public static IEndpointRouteBuilder MapConnectToken(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/oauth/token", HandleAsync);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context, ConnectorSettings settings, NpgsqlDataSource source, TimeProvider clock, ILoggerFactory loggers, CancellationToken ct)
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

        var form = await ReadFormAsync(context.Request, ct) ?? [];
        var clientId = ClientId(form, context.Request);
        var app = ConnectedApps.ByClientId(clientId);
        var error = Fault(form, app, settings);
        if (error is null)
        {
            if (await ExchangeAsync(source, form, app!, clock.GetUtcNow(), ct) is { } keys)
            {
                return Results.Json(keys, IdentityJson.Answers.Keys);
            }

            error = "invalid_grant";
        }

        LogRefused(loggers.CreateLogger("Tsr.Identity.Api.Connector"), error, LoggedGrant(form), app?.Name ?? ConnectorKeys.ForLog(clientId));
        return Refuse(error);
    }

    // What is wrong with a request before its key is looked at, as the standard names it; null when nothing is.
    private static string? Fault(Dictionary<string, StringValues> form, ConnectedApp? app, ConnectorSettings settings)
    {
        var grant = Value(form, "grant_type");
        if (grant.Length == 0 || Single.Any(name => Field(form, name, out var values) && values.Count > 1))
        {
            return "invalid_request";
        }

        if (!Grants.Contains(grant))
        {
            return "unsupported_grant_type";
        }

        if (app is null)
        {
            return "invalid_client";
        }

        var resource = Value(form, "resource");
        return resource.Length == 0 || resource == settings.Resource ? null : "invalid_target";
    }

    // Null when the code or renewal key is refused.
    private static async Task<ConnectorAnswers.Keys?> ExchangeAsync(
        NpgsqlDataSource source, Dictionary<string, StringValues> form, ConnectedApp app, DateTimeOffset now, CancellationToken ct)
    {
        var byCode = Value(form, "grant_type") == "authorization_code";
        var key = Value(form, byCode ? "code" : "refresh_token");
        var redirect = Value(form, "redirect_uri");
        var challenge = byCode ? ConnectorKeys.Challenge(Value(form, "code_verifier")) : null;
        // The database takes no NUL byte in text.
        if (!ConnectorKeys.IsKey(key) || (byCode && challenge is null) || redirect.Contains('\0'))
        {
            return null;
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
                return new ConnectorAnswers.Keys(access, "Bearer", (int)AppConnections.AccessLife.TotalSeconds, renewal ?? key, Connector.Scope);
            }
        }

        // The transaction is closed first: one connection at a time.
        await AppConnections.EndIfReusedAsync(source, key, now, ct);
        return null;
    }

    // The form's client_id; without one, the name in a Basic header (RFC 6749 2.3.1), which an app that asked for a secret may use. We give no secret, so
    // the one it sends is not read: the code's verifier, or the renewal key, is the proof.
    private static string ClientId(Dictionary<string, StringValues> form, HttpRequest request)
    {
        if (form.ContainsKey("client_id"))
        {
            return Value(form, "client_id");
        }

        if (!AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var header) || !"Basic".Equals(header.Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var bytes = new byte[header.Parameter?.Length ?? 0];
        if (!Convert.TryFromBase64String(header.Parameter ?? string.Empty, bytes, out var length))
        {
            return string.Empty;
        }

        var credentials = Encoding.UTF8.GetString(bytes, 0, length);
        var colon = credentials.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? string.Empty : Uri.UnescapeDataString(credentials[..colon]);
    }

    // One of ours or "other": a stranger's text here could pass for the app that follows it on the line.
    private static string LoggedGrant(Dictionary<string, StringValues> form) => Value(form, "grant_type") is var grant && Grants.Contains(grant) ? grant : "other";

    // Null when it is not a form, or longer than any real one.
    private static async Task<Dictionary<string, StringValues>?> ReadFormAsync(HttpRequest request, CancellationToken ct)
    {
        if (request.ContentType?.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) != true)
        {
            return null;
        }

        var buffer = new byte[MaxFormBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        return length > MaxFormBytes ? null : QueryHelpers.ParseQuery(Encoding.UTF8.GetString(buffer, 0, length));
    }

    private static bool Field(Dictionary<string, StringValues> form, string name, out StringValues values) => form.TryGetValue(name, out values);

    private static string Value(Dictionary<string, StringValues> form, string name) => Field(form, name, out var values) ? values.ToString() : string.Empty;

    private static IResult Refuse(string error, int status = StatusCodes.Status400BadRequest) =>
        Results.Json(new ConnectorAnswers.Refused(error), IdentityJson.Answers.Refused, statusCode: status);

    // How an app that fails after Allow is diagnosed: the reason and the app, never a code, a key or a secret.
    [LoggerMessage(Level = LogLevel.Warning, Message = "connector.token_refused error={Error} grant={Grant} app={App}")]
    private static partial void LogRefused(ILogger logger, string error, string grant, string app);
}
