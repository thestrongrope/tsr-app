using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Notifications.Api.Domain;
using Tsr.Notifications.Api.Workers;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Features.WhatsappReminderUpdate;

// Slice: PUT /admin/whatsapp/reminders/{reminder_id} {gender, city, country, levels, lang, leewayDays, timezone, weekday, sendTime, scheduleOn, enabled} -> {reminder}: change the fields sent (a key that is present counts,
// even null; any other key is ignored). Order: whatsapp:manage (403), the body (422 "Invalid JSON body"), a string with a NUL byte or over 500 characters (422), the id (PHP's (int) of the segment; 0 or less is 400 "missing or invalid id"),
// the reminder (404 "reminder not found"; an id too big for the table is not found), then the rules of ReminderFields (400 with their text, nothing saved). When no known key was sent nothing is written (updated_by and updated_at stay).
// The answer is the reminder as it now is. updated_by is the caller's token. Event: none (PHP logs whatsapp.reminder_updated, field names only).
// PHP: routes/whatsapp_reminders.php route_admin_whatsapp_reminder_update (:106); the old notifier's PUT /reminders/{id} (server.js :39, reminder-fields.js). Contract: spec/api.yaml.
internal static partial class WhatsappReminderUpdateSlice
{
    private static readonly (string App, string Notifier)[] Names =
    [
        ("gender", "gender"), ("city", "city"), ("country", "country"), ("levels", "levels"), ("lang", "lang"),
        ("leewayDays", "leeway_days"), ("timezone", "timezone"), ("weekday", "weekday"),
        ("sendTime", "send_time"), ("scheduleOn", "schedule_on"), ("enabled", "enabled"),
    ];

    internal sealed record Updated(WhatsAppReminder Reminder);

    [LoggerMessage(Level = LogLevel.Information, Message = "whatsapp.reminder_updated reminder={Reminder} fields={Fields}")]
    private static partial void LogUpdated(ILogger logger, long reminder, string fields);

    public static IEndpointRouteBuilder MapWhatsappReminderUpdate(this IEndpointRouteBuilder routes)
    {
        routes.MapPut("/admin/whatsapp/reminders/{reminder_id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string reminder_id, HttpContext context, Permissions permissions, NpgsqlDataSource db, TimeProvider clock, ILogger<Notifier> log, CancellationToken ct)
    {
        var (caller, refusal) = await NotifierAccess.RequireManagerAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var (fields, problem) = GivenFields(body!);
        if (problem is not null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, problem);
        }

        var id = NotifierAccess.IdOf(reminder_id);
        if (id <= 0)
        {
            return Problem.Detail(StatusCodes.Status400BadRequest, "missing or invalid id");
        }

        var current = id <= int.MaxValue ? await WhatsAppLedger.ReminderAsync(db, (int)id, ct) : null;
        if (current is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "reminder not found");
        }

        var checkedEdit = ReminderFields.Check(fields, current);
        if (!checkedEdit.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status400BadRequest, checkedEdit.Error!);
        }

        if (checkedEdit.Value!.Any && !await WhatsAppAdminLedger.UpdateReminderAsync(db, current.Id, checkedEdit.Value, caller!.Token, clock.GetUtcNow(), ct))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "reminder not found");
        }

        var changed = string.Join(',', fields.Keys);
        LogUpdated(log, id, changed);
        var now = await WhatsAppLedger.ReminderAsync(db, current.Id, ct);
        return now is null
            ? Problem.Detail(StatusCodes.Status404NotFound, "reminder not found")
            : Results.Json(new Updated(NotifierRows.Wire(now)), NotificationsJson.Answers.Updated);
    }

    /// <summary>The known keys the body holds, by the rules' (snake_case) names; or the 422 text of the first string with a NUL byte or over 500 characters.</summary>
    private static (Dictionary<string, JsonElement> Fields, string? Problem) GivenFields(JsonBody body)
    {
        var fields = new Dictionary<string, JsonElement>();
        foreach (var (app, notifierName) in Names.Where(name => body.Has(name.App)))
        {
            var problem = NotifierAccess.JsonTextProblem(app, body.Get(app), NotifierAccess.MaxFieldText);
            if (problem is not null)
            {
                return ([], problem);
            }

            fields[notifierName] = body.Get(app);
        }

        return (fields, null);
    }
}
