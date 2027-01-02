using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api;
using Tsr.Identity.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectRequestGet;

// Slice: GET /connected-apps/requests/{id} -> {app, changes, feedback, mcqs, reports}: the name the Allow page shows (REP-R83), and for a super admin that the app would make changes (REP-R181),
// and for somebody who may review feedback that they can let it read and answer it (REP-R203),
// and for whoever holds an MCQ permission that they can let it save draft translations (REP-R204). A member; 404 while the connector is off (before the sign-in),
// 404 for a request that is unknown, answered, over (10 minutes) or of an app since taken off the list; 403 for a member who may not connect.

internal static class ConnectRequestGetSlice
{
    public static IEndpointRouteBuilder MapConnectRequestGet(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/connected-apps/requests/{id}", HandleAsync).RequireMember(precheck: Connector.Off);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, HttpContext context, ConnectorSettings settings, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var app = ConnectorKeys.IsKey(id) ? await AppConnections.RequestedAppAsync(source, id, clock.GetUtcNow(), ct) : null;
        if (app is null || !ConnectedApps.IsListed(app))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "This sign-in request is not there any more");
        }

        var caller = context.GetCaller()!;
        if (!await Connector.MayConnectAsync(settings, permissions, caller, ct))
        {
            return Problem.Forbidden();
        }

        var changes = await permissions.IsSuperAdminAsync(caller, ct);
        var feedback = await FeedbackChanges.MayAsync(permissions, caller, ct);
        var mcqs = await AssessmentCommands.MayTranslateAsync(permissions, caller, ct);
        var reports = await permissions.CanAsync(caller, "reports:read", AccessTarget.None, ct);
        return Results.Json(new ConnectorAnswers.RequestingApp(ConnectedAppTitles.Of(app), changes, feedback, mcqs, reports), IdentityJson.Answers.RequestingApp);
    }
}
