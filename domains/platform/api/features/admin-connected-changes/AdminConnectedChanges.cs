using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Features.AdminConnectedChanges;

// Slice: GET /admin/connected-changes?page= -> {changes: [{id, by, app, madeAt, lines}], page, pages}: the changes made through AI apps, newest first, 50 a page (REP-R180).
// Sign-in (401), super admin only (403), then the page (422). Contract: spec/api.yaml.

internal static class AdminConnectedChangesSlice
{
    private const int LastPage = 100_000;

    internal sealed record ConnectedChange(int Id, string By, string App, string MadeAt, IReadOnlyList<string> Lines);

    internal sealed record ConnectedChangesAnswer(IReadOnlyList<ConnectedChange> Changes, int Page, int Pages);

    public static IEndpointRouteBuilder MapAdminConnectedChanges(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/connected-changes", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.IsSuperAdminAsync(caller, ct))
        {
            return Problem.Forbidden();
        }

        var sent = context.Request.Query["page"].ToString();
        var page = 1;
        if (sent.Length > 0 && (!int.TryParse(sent, NumberStyles.None, CultureInfo.InvariantCulture, out page) || page is < 1 or > LastPage))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "page must be a whole number from 1");
        }

        var made = await ConnectedChanges.ListAsync(source, page, ct);
        ConnectedChange[] changes = [.. made.Changes.Select(c => new ConnectedChange(
            c.Id, c.By, ConnectedAppTitles.Of(c.App), c.MadeAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), c.Lines))];
        return Results.Json(new ConnectedChangesAnswer(changes, page, made.Pages), PlatformJson.Answers.ConnectedChangesAnswer);
    }
}
