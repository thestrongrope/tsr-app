using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Identity.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Features.AdminConnectedApps;

// Slice: GET /admin/connected-apps and DELETE /admin/connected-apps/{id}: a super admin sees everyone's connected AI apps, with the person's name, and ends any (REP-R85).
// 404 while the connector is off (before the sign-in); 403 for anyone else.

internal static class AdminConnectedAppsSlice
{
    private const int SuperAdminRole = 1;

    public static IEndpointRouteBuilder MapAdminConnectedApps(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/connected-apps", ListAsync).RequireMember(precheck: Connector.Off);
        routes.MapDelete("/admin/connected-apps/{id}", EndAsync).RequireMember(precheck: Connector.Off);
        return routes;
    }

    private static async Task<IResult> ListAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        if (await RefusalAsync(context, permissions, ct) is { } refusal)
        {
            return refusal;
        }

        var rows = await AppConnections.ListAllAsync(source, clock.GetUtcNow(), ct);
        return Results.Json(new ConnectorAnswers.Everyone([.. rows.Select(ConnectorAnswers.OfPerson)]), IdentityJson.Answers.Everyone);
    }

    private static async Task<IResult> EndAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        if (await RefusalAsync(context, permissions, ct) is { } refusal)
        {
            return refusal;
        }

        return int.TryParse(id, out var number) && await AppConnections.EndAsync(source, number, userId: null, clock.GetUtcNow(), ct)
            ? Results.NoContent()
            : Problem.Detail(StatusCodes.Status404NotFound, "Connection not found");
    }

    private static async Task<IResult?> RefusalAsync(HttpContext context, Permissions permissions, CancellationToken ct) =>
        await permissions.RoleIdAsync(context.GetCaller()!, ct) == SuperAdminRole ? null : Problem.Forbidden();
}
