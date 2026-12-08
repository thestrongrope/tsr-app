using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Notifications.Api.Domain;
using Tsr.Notifications.Api.Workers;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Features.WhatsappRun;

// Slice: GET /admin/whatsapp/runs/{run_id} -> {run, messages}: the run, with its error text, and each teacher it handled in the order recorded (at most 5000). whatsapp:manage (403). The id is PHP's (int) of the segment;
// 0 or less is 400 "missing or invalid id", an id with no run is 404 "run not found". A queued run is shown as running. Read from this domain's tables; the gateway is not asked.
// PHP: routes/whatsapp_reminders.php route_admin_whatsapp_run (:145); the old notifier's GET /runs/{id} and /runs/{id}/messages (db.js getRunById, getRunMessages). Contract: spec/api.yaml.
internal static class WhatsappRunSlice
{
    internal sealed record Detail(WhatsAppRun Run, IEnumerable<WhatsAppMessage> Messages);

    public static IEndpointRouteBuilder MapWhatsappRun(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/whatsapp/runs/{run_id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string run_id, HttpContext context, Permissions permissions, NpgsqlDataSource db, CancellationToken ct)
    {
        var (_, refusal) = await NotifierAccess.RequireManagerAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var id = NotifierAccess.IdOf(run_id);
        if (id <= 0)
        {
            return Problem.Detail(StatusCodes.Status400BadRequest, "missing or invalid id");
        }

        var run = await WhatsAppAdminLedger.RunAsync(db, id, ct);
        if (run is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "run not found");
        }

        var messages = await WhatsAppAdminLedger.MessagesAsync(db, id, ct);
        return Results.Json(new Detail(NotifierRows.Wire(run), messages.Select(NotifierRows.Wire).ToList()), NotificationsJson.Answers.Detail);
    }
}
