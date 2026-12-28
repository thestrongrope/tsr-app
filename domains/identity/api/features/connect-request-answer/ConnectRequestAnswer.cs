using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectRequestAnswer;

// Slice: POST /connected-apps/requests/{id}/allow and /refuse -> {redirect}: the answer of the person on the Allow page. A request is answered once.
// Allow (403 for a member who may not connect) makes the connection and its code, which lasts 60 seconds and belongs to this member; refuse sends the app access_denied.

internal static class ConnectRequestAnswerSlice
{
    private const string Gone = "This sign-in request is not there any more";

    public static IEndpointRouteBuilder MapConnectRequestAnswer(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/connected-apps/requests/{id}/allow", AllowAsync).RequireMember(precheck: Connector.Off);
        routes.MapPost("/connected-apps/requests/{id}/refuse", RefuseAsync).RequireMember(precheck: Connector.Off);
        return routes;
    }

    private static async Task<IResult> AllowAsync(
        string id, HttpContext context, ConnectorSettings settings, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller()!;
        if (!await Connector.MayConnectAsync(settings, permissions, caller, ct))
        {
            return Problem.Forbidden();
        }

        if (!ConnectorKeys.IsKey(id))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, Gone);
        }

        var now = clock.GetUtcNow();
        await using var tx = await source.BeginAsync(ct);
        var request = await AppConnections.ConsumeRequestAsync(tx, id, AppsOn(settings), now, ct);
        if (request is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, Gone);
        }

        var code = ConnectorKeys.New();
        await AppConnections.AddConnectionAsync(tx, caller.UserId, code, id, request.App, now, ct);
        await tx.CommitAsync(ct);
        return ReturnTo(Connector.Back(request.RedirectUri, "code", code, request.State, settings.Url));
    }

    private static async Task<IResult> RefuseAsync(string id, ConnectorSettings settings, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        if (!ConnectorKeys.IsKey(id))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, Gone);
        }

        await using var tx = await source.BeginAsync(ct);
        var request = await AppConnections.ConsumeRequestAsync(tx, id, AppsOn(settings), clock.GetUtcNow(), ct);
        if (request is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, Gone);
        }

        await tx.CommitAsync(ct);
        return ReturnTo(Connector.Back(request.RedirectUri, "error", "access_denied", request.State, settings.Url));
    }

    private static string[] AppsOn(ConnectorSettings settings) => [.. settings.Apps.Select(a => a.Name)];

    private static IResult ReturnTo(string address) => Results.Json(new ConnectorAnswers.ReturnTo(address), IdentityJson.Answers.ReturnTo);
}
