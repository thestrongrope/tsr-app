using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api;
using Tsr.Identity.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.ConnectRequestAnswer;

// Slice: POST /connected-apps/requests/{id}/allow and /refuse -> {redirect}: the answer of the person on the Allow page. A request is answered once.
// Allow (403 for a member who may not connect) makes the connection and its code, which lasts 60 seconds and belongs to this member; refuse sends the app access_denied.
// Allow takes an optional body {changes: true}: only then, and only for a super admin, may the connection make changes (REP-R181). A page that sends nothing leaves the app reading only.
// Drafting MCQ translations has its own consent too (REP-R204): {mcqs: true}, from somebody who holds either MCQ permission.
// Feedback has its own consent (REP-R203): {feedback: true}, from somebody who may review feedback (feedback:review), with or without changes. An older page sends {changes: true} alone.

internal static class ConnectRequestAnswerSlice
{
    private const string Gone = "This sign-in request is not there any more";

    private static readonly string[] Listed = [.. ConnectedApps.All.Select(a => a.Name)];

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

        var (body, unreadable) = await RequestBodies.ReadAsync(context.Request, ct);
        if (unreadable is not null)
        {
            return unreadable;
        }

        var changes = body!.Get("changes").ValueKind == JsonValueKind.True && await permissions.IsSuperAdminAsync(caller, ct);
        var feedback = body.Get("feedback").ValueKind == JsonValueKind.True && await FeedbackChanges.MayAsync(permissions, caller, ct);
        var mcqs = body.Get("mcqs").ValueKind == JsonValueKind.True && await AssessmentCommands.MayTranslateAsync(permissions, caller, ct);
        var now = clock.GetUtcNow();
        await using var tx = await source.BeginAsync(ct);
        var request = await AppConnections.ConsumeRequestAsync(tx, id, Listed, now, ct);
        if (request is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, Gone);
        }

        var code = ConnectorKeys.New();
        await AppConnections.AddConnectionAsync(tx, caller.UserId, code, id, request.App, new Consents(changes, feedback, mcqs), now, ct);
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
        var request = await AppConnections.ConsumeRequestAsync(tx, id, Listed, clock.GetUtcNow(), ct);
        if (request is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, Gone);
        }

        await tx.CommitAsync(ct);
        return ReturnTo(Connector.Back(request.RedirectUri, "error", "access_denied", request.State, settings.Url));
    }

    private static IResult ReturnTo(string address) => Results.Json(new ConnectorAnswers.ReturnTo(address), IdentityJson.Answers.ReturnTo);
}
