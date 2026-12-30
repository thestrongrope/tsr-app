using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectMetadata;

// Slice: the two public documents an AI app reads to find the sign-in: GET /.well-known/oauth-protected-resource/mcp (RFC 9728) and
// GET /.well-known/oauth-authorization-server (RFC 8414). Our own addresses, from the settings; no database. 404 while the connector is off; 120 a minute an address.

internal static class ConnectMetadataSlice
{
    private const int PerMinute = 120;

    private static readonly string[] Scopes = [Connector.Scope];

    public static IEndpointRouteBuilder MapConnectMetadata(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/.well-known/oauth-protected-resource/mcp", Resource);
        routes.MapGet("/.well-known/oauth-authorization-server", Server);
        return routes;
    }

    private static IResult Resource(HttpContext context, ConnectorSettings settings) => Guard(context) ?? Results.Json(
        new ConnectorAnswers.ProtectedResource(settings.Resource, [settings.Url], Scopes, ["header"]),
        IdentityJson.Answers.ProtectedResource);

    private static IResult Server(HttpContext context, ConnectorSettings settings) => Guard(context) ?? Results.Json(
        new ConnectorAnswers.AuthorizationServer(
            settings.Url,
            settings.Url + "/oauth/authorize",
            settings.Url + "/oauth/token",
            settings.Url + "/oauth/register",
            ["code"],
            ["authorization_code", "refresh_token"],
            ["S256"],
            ["none"],
            true,
            true,
            Scopes),
        IdentityJson.Answers.AuthorizationServer);

    private static IResult? Guard(HttpContext context) =>
        Connector.Off(context)
        ?? (Connector.Allow(context, "connect_metadata", PerMinute) ? null : Problem.Detail(StatusCodes.Status429TooManyRequests, "Too many requests"));
}
