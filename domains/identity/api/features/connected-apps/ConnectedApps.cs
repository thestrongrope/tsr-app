using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectedAppsOwn;

// Slice: GET /connected-apps and DELETE /connected-apps/{id}: a member's own connected AI apps (REP-R85). A member who may no longer connect still sees and ends theirs;
// canConnect says whether to offer the address. 404 while the connector is off (before the sign-in), and for a connection that is not theirs or already over.

internal static class ConnectedAppsSlice
{
    public static IEndpointRouteBuilder MapConnectedApps(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/connected-apps", ListAsync).RequireMember(precheck: Connector.Off);
        routes.MapDelete("/connected-apps/{id}", EndAsync).RequireMember(precheck: Connector.Off);
        return routes;
    }

    private static async Task<IResult> ListAsync(
        HttpContext context, ConnectorSettings settings, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller()!;
        var canConnect = await Connector.MayConnectAsync(settings, permissions, caller, ct);
        var rows = await AppConnections.ListAsync(source, caller.UserId, clock.GetUtcNow(), ct);
        return Results.Json(
            new ConnectorAnswers.Mine(canConnect, settings.Resource, [.. rows.Select(ConnectorAnswers.Of)]),
            IdentityJson.Answers.Mine);
    }

    private static async Task<IResult> EndAsync(string id, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct) =>
        int.TryParse(id, out var number) && await AppConnections.EndAsync(source, number, context.GetCaller()!.UserId, clock.GetUtcNow(), ct)
            ? Results.NoContent()
            : NoConnection();

    private static IResult NoConnection() => Problem.Detail(StatusCodes.Status404NotFound, "Connection not found");
}
