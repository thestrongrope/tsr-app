using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Notifications.Api.Domain;
using Tsr.Notifications.Api.Workers;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Features.WhatsappReminders;

// Slice: GET /admin/whatsapp/reminders -> {reminders: [...]}: every reminder with its audience, language and schedule, by id (at most 200). whatsapp:manage (403). Read from notifications.notifier_reminders; the gateway is not asked.
// PHP: routes/whatsapp_reminders.php route_admin_whatsapp_reminders (:92); the old notifier's GET /reminders (db.js getReminders). Contract: spec/api.yaml.
internal static class WhatsappRemindersSlice
{
    internal sealed record Listed(IEnumerable<WhatsAppReminder> Reminders);

    public static IEndpointRouteBuilder MapWhatsappReminders(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/whatsapp/reminders", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, Permissions permissions, NpgsqlDataSource db, CancellationToken ct)
    {
        var (_, refusal) = await NotifierAccess.RequireManagerAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var rows = await WhatsAppAdminLedger.AllRemindersAsync(db, ct);
        return Results.Json(new Listed(rows.Select(NotifierRows.Wire).ToList()), NotificationsJson.Answers.RemindersListed);
    }
}
