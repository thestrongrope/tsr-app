using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportMessage;

// Slice: POST /saved-reports/{key}/rows/{id}/message {gender?, from?, to?, open} -> {text}, and with open: true {text, number}: the WhatsApp message to one class's teacher. Contract: spec/api.yaml.
// Order: sign-in (401), the report (404), the body (422), access (403), dates (422), time (503) and size (422), the class in the reader's report (404), the number (403); with open: the hourly limit (429) and the record (409, or 500 when it cannot be written).
// The number leaves only after the record is committed. Nothing here logs it, the text or a name.

internal static class ReportMessageSlice
{
    private const int MostPerHour = 60;

    internal sealed record Answer(string Text, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Number);

    public static IEndpointRouteBuilder MapReportMessage(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/saved-reports/{key}/rows/{id}/message", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string key, string id, HttpContext context, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct)
    {
        context.Response.Headers.CacheControl = "no-store";
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var definition = ReportCatalog.Find(key);
        if (definition is not { HasMessage: true })
        {
            return ReportOpening.UnknownReport();
        }

        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (badBody is not null)
        {
            return badBody;
        }

        // Strictly a number: anything else is no class, which 0 asks for.
        var classId = int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
        var ask = new ClassReportAsk(ReportOpening.GenderOf(TextOf(body!.Get("gender"))), TextOf(body.Get("from")), TextOf(body.Get("to")), classId);
        var (message, refusal) = await ReportOpening.InTimeAsync<TeacherMessage>(
            context, definition, limits, async within => Of(await reports.MessageAsync(definition.Source, caller, ask, within)), ct);
        if (message is null)
        {
            return refusal!;
        }

        if (message is not { Number: { } mobile, TeacherToken: { } teacher })
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "This teacher's number is not available to you");
        }

        if (body.Get("open").ValueKind != JsonValueKind.True)
        {
            return Results.Json(new Answer(message.Text, null), ReportingJson.Answers.MessageAnswer);
        }

        var recorded = await ReportMessages.OpenAsync(db, new ReportMessageOpened(caller.UserId, teacher, classId, definition.Key), MostPerHour, ct);
        return recorded switch
        {
            ReportMessageResult.Recorded => Results.Json(new Answer(message.Text, mobile), ReportingJson.Answers.MessageAnswer),
            ReportMessageResult.TooMany => Problem.Detail(StatusCodes.Status429TooManyRequests, "You have opened 60 messages in the last hour. Please try again later."),
            _ => Problem.Detail(StatusCodes.Status409Conflict, "This message can no longer be opened."),
        };
    }

    private static (TeacherMessage? Message, IResult? Refusal) Of(TeacherMessageResult result)
    {
        if (result.Message is { } message)
        {
            return (message, null);
        }

        if (result.NoAccess || result.Invalid is not null)
        {
            return (null, ReportOpening.Refused(result.NoAccess, result.Invalid));
        }

        return (null, result.Complete ? Problem.Detail(StatusCodes.Status404NotFound, "Class not found") : ReportOpening.Incomplete());
    }

    // Null when not sent or null; else the value as text, so that 2 and "2" are both ladies.
    private static string? TextOf(JsonElement value) =>
        value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : PhpValue.Text(value);
}
