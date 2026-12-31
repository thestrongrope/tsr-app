using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Identity.Api.Domain;

namespace Tsr.Identity.Api.Features.ConnectAuthorize;

// Slice: GET /oauth/authorize, the start of a sign-in (authorization code with PKCE). Public; 404 while the connector is off; 30 a minute an address.
// Until the app and its return address are proven (REP-R148) a fault is a plain 400 page and nothing is redirected; after that the app is told on its own
// address (RFC 6749 4.1.2.1). A good request is kept for 10 minutes, belongs to nobody, and the browser goes to the web app's Allow page.

internal static partial class ConnectAuthorizeSlice
{
    private const string LogName = "Tsr.Identity.Api.Connector";
    private const int PerMinute = 30;

    // An app may send a long one (Gemini's is over 1,000) and refuses a return without it. The server takes no request line over 8 KB.
    private const int MaxStateLength = 8000;

    private static readonly string[] Single = ["response_type", "state", "code_challenge", "code_challenge_method", "resource"];

    public static IEndpointRouteBuilder MapConnectAuthorize(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/oauth/authorize", HandleAsync);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context, ConnectorSettings settings, NpgsqlDataSource source, TimeProvider clock, ILoggerFactory loggers, CancellationToken ct)
    {
        if (Connector.Off(context) is { } off)
        {
            return off;
        }

        if (!Connector.Allow(context, "connect_authorize", PerMinute))
        {
            return Page(StatusCodes.Status429TooManyRequests, "Too many sign-in attempts. Wait a minute and start again in the AI app.");
        }

        var query = context.Request.Query;
        var app = query["client_id"] is [{ } clientId] ? ConnectedApps.ByClientId(clientId) : null;
        if (app is null)
        {
            LogUnknownClient(loggers.CreateLogger(LogName), ConnectorKeys.ForLog(query["client_id"].ToString()));
            return Page(StatusCodes.Status400BadRequest, "This AI app is not on the list of apps that may connect.");
        }

        if (query["redirect_uri"] is not [{ Length: <= 200 } redirect] || !app.Allows(redirect))
        {
            LogUnlistedAddress(loggers.CreateLogger(LogName), app.Name, ConnectorKeys.ForLog(query["redirect_uri"].ToString()));
            return Page(StatusCodes.Status400BadRequest, "This sign-in asks to return to an address that is not the AI app's.");
        }

        var state = query["state"] is [{ } sent] && Storable(sent) ? sent : null;
        var fault = Fault(query, settings);
        if (fault is not null)
        {
            LogRefused(loggers.CreateLogger(LogName), fault, app.Name, query["state"].ToString().Length);
            return Results.Redirect(Connector.Back(redirect, "error", fault, state, settings.Url));
        }

        var now = clock.GetUtcNow();
        var request = ConnectorKeys.New();
        await AppConnections.SweepAsync(source, now, ct);
        await AppConnections.AddRequestAsync(
            source, request, new SignInRequest(app.Name, redirect, state, ConnectorKeys.SentChallenge(query["code_challenge"])!), now, ct);
        return Results.Redirect(settings.WebUrl + "/#/connect?request=" + request);
    }

    // The database takes no NUL byte in text.
    private static bool Storable(string state) => state.Length <= MaxStateLength && !state.Contains('\0');

    // What is wrong with a request whose app and return address are proven, as the standard names it; null when nothing is.
    private static string? Fault(IQueryCollection query, ConnectorSettings settings)
    {
        if (Single.Any(name => query[name].Count > 1) || !Storable(query["state"].ToString()))
        {
            return "invalid_request";
        }

        if (query["response_type"].ToString() != "code")
        {
            return "unsupported_response_type";
        }

        if (query["code_challenge_method"].ToString() != "S256" || ConnectorKeys.SentChallenge(query["code_challenge"]) is null)
        {
            return "invalid_request";
        }

        var resource = query["resource"].ToString();
        return resource.Length == 0 || resource == settings.Resource ? null : "invalid_target";
    }

    // Our own page for a stranger: fixed text only, nothing the request sent.
    private static IResult Page(int status, string text) => Results.Text(text, "text/plain; charset=utf-8", statusCode: status);

    // Why a proven app was sent back at once, which the app itself seldom shows.
    [LoggerMessage(Level = LogLevel.Warning, Message = "connector.sign_in_refused error={Error} app={App} state_length={StateLength}")]
    private static partial void LogRefused(ILogger logger, string error, string app, int stateLength);

    // Both lines, made safe for the log, are how a genuine app that is new or has moved is found (domain/ConnectedApps.cs).
    [LoggerMessage(Level = LogLevel.Warning, Message = "connector.unknown_client client_id={ClientId}")]
    private static partial void LogUnknownClient(ILogger logger, string clientId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "connector.unlisted_address at=authorize app={App} address={Address}")]
    private static partial void LogUnlistedAddress(ILogger logger, string app, string address);
}
