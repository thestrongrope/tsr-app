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

namespace Tsr.Notifications.Api.Features.WhatsappTest;

// Slice: POST /admin/whatsapp/test {mobile, message} -> {runId, status}: ONE real WhatsApp message to one number, sent now through the gateway (not by a worker) and recorded as a run of status test with its one message.
// Order, as the old notifier did it: whatsapp:manage (403), the body (422 "Invalid JSON body"), a NUL byte or too long a text (422, deviation: a mobile over 40 characters or a message over 4096), a run queued or running (409 "a run is already
// in progress"), mobile and message both given (each is its text trimmed, or empty when it is not a string: 400 "mobile and message are required"), the gateway connected (409 "WhatsApp not connected"; a gateway that cannot be asked is its own
// 502 "notifier unreachable"), a number WhatsApp can use (400 "invalid mobile number"), the send. A send the gateway refuses is 500 with the gateway's error text and is recorded as failed. The record is written after the answer, as one statement,
// and already finished, so the worker's recovery of left-over runs never meets it. Event: none (PHP logs whatsapp.test_sent with the run id only; never the number or the text).
// PHP: routes/whatsapp_reminders.php route_admin_whatsapp_test (:176); the old notifier's POST /send-test (server.js :141). Contract: spec/api.yaml.
internal static partial class WhatsappTestSlice
{
    private const int MaxMobile = 40;

    internal sealed record Sent(long RunId, string Status);

    [LoggerMessage(Level = LogLevel.Information, Message = "whatsapp.test_sent run={Run}")]
    private static partial void LogSent(ILogger logger, long run);

    [LoggerMessage(Level = LogLevel.Information, Message = "whatsapp.test_failed run={Run}")]
    private static partial void LogFailed(ILogger logger, long run);

    public static IEndpointRouteBuilder MapWhatsappTest(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/whatsapp/test", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    /// <summary>PHP <c>is_string($body[$key] ?? null) ? trim($body[$key]) : ''</c>.</summary>
    internal static string TextOf(JsonBody body, string key)
    {
        var value = body.Get(key);
        return value.ValueKind == JsonValueKind.String ? PhpText.Trim(value.GetString()!) : string.Empty;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context, Permissions permissions, NpgsqlDataSource db, INotifier gateway, TimeProvider clock, ILogger<Notifier> log, CancellationToken ct)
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

        var mobile = TextOf(body!, "mobile");
        var message = TextOf(body!, "message");
        var problem = NotifierAccess.TextProblem("mobile", mobile, MaxMobile) ?? NotifierAccess.TextProblem("message", message, NotifierAccess.MaxText);
        if (problem is not null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, problem);
        }

        var refused = await CheckAsync(db, gateway, mobile, message, ct);
        if (refused is not null)
        {
            return refused;
        }

        var number = ReminderMobile.Format(mobile);
        var answer = await gateway.SendAsync(number, message, ct);
        var failure = answer.Status == StatusCodes.Status200OK ? null : NotifierGateway.FailureText(answer);
        var runId = await WhatsAppAdminLedger.RecordTestAsync(db, caller!.Token, number, message, failure, clock.GetUtcNow(), ct);
        if (failure is not null)
        {
            LogFailed(log, runId);
            return Problem.Detail(StatusCodes.Status500InternalServerError, failure);
        }

        LogSent(log, runId);
        return Results.Json(new Sent(runId, "sent"), NotificationsJson.Answers.TestSent);
    }

    // The old notifier's checks in its order; null when the message may be sent.
    private static async Task<IResult?> CheckAsync(NpgsqlDataSource db, INotifier gateway, string mobile, string message, CancellationToken ct)
    {
        if (await WhatsAppAdminLedger.RunInFlightAsync(db, ct))
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "a run is already in progress");
        }

        if (mobile.Length == 0 || message.Length == 0)
        {
            return Problem.Detail(StatusCodes.Status400BadRequest, "mobile and message are required");
        }

        var status = await gateway.StatusAsync(ct);
        var (_, failed) = NotifierAsk.Interpret(status);
        if (failed is not null)
        {
            return failed;
        }

        if (!NotifierGateway.IsConnected(status))
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "WhatsApp not connected");
        }

        return ReminderMobile.Format(mobile).Length == 0 ? Problem.Detail(StatusCodes.Status400BadRequest, "invalid mobile number") : null;
    }
}
