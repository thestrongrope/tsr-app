using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Content.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Features.Calendar;

// Slice: GET /calendar -> the last accepted list of calendars with their month starts and events, as stored; two empty lists before the first one.
// Any signed-in member (no permission); a first sign-in creates the member's row. No paging, ETag or cache headers. Contract: spec/api.yaml.

internal static class CalendarSlice
{
    public static IEndpointRouteBuilder MapEventCalendar(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/calendar", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, CancellationToken ct)
    {
        if (context.GetCaller() is null)
        {
            return Problem.Unauthenticated();
        }

        var stored = await source.ListAsync(
            $"""select document::text as "Document" from content.event_calendar where id = 1""",
            row => row.TextOrNull("Document"),
            ct);
        return stored is [string document]
            ? Results.Text(document, "application/json; charset=utf-8")
            : Results.Json(new EventCalendar([], []), ContentJson.Answers.EventCalendar);
    }
}
