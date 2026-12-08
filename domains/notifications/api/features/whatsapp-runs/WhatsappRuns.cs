using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Notifications.Api.Domain;
using Tsr.Notifications.Api.Workers;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Features.WhatsappRuns;

// Slice: GET /admin/whatsapp/runs?reminderId=&limit= -> {runs: [...]}: recent runs, newest first, without an error text and without the admin's rewind markers. whatsapp:manage (403). A query value counts only when it is plain digits
// (PHP ctype_digit), at most 18 of them (deviation: PHP forwards any length); the last of a repeated key counts. As the old notifier read them: no limit, or 0, is 10, and the most is 100; a reminder of 0 is every reminder.
// A queued run is shown as running (the app polls only while a run is running). Read from notifications.notifier_runs; the gateway is not asked.
// PHP: routes/whatsapp_reminders.php route_admin_whatsapp_runs (:130); the old notifier's GET /recent-runs (db.js getRecentRuns). Contract: spec/api.yaml.
internal static class WhatsappRunsSlice
{
    private const int MaxDigits = 18;

    internal sealed record Listed(IEnumerable<WhatsAppRun> Runs);

    public static IEndpointRouteBuilder MapWhatsappRuns(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/whatsapp/runs", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    internal static string? Digits(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= MaxDigits && value.All(char.IsAsciiDigit) ? value : null;

    private static long? Number(string? value) =>
        Digits(value) is { } digits ? long.Parse(digits, CultureInfo.InvariantCulture) : null;

    private static async Task<IResult> HandleAsync(HttpContext context, Permissions permissions, NpgsqlDataSource db, CancellationToken ct)
    {
        var (_, refusal) = await NotifierAccess.RequireManagerAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var query = context.Request.Query;
        var reminder = Number(query["reminderId"].LastOrDefault());
        var runs = await WhatsAppAdminLedger.RecentRunsAsync(db, Number(query["limit"].LastOrDefault()), reminder is 0 ? null : reminder, ct);
        return Results.Json(new Listed(runs.Select(NotifierRows.Wire).ToList()), NotificationsJson.Answers.RunsListed);
    }
}
