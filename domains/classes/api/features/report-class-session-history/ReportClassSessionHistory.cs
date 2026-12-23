using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportClassSessionHistory;

// Slice: GET /reports/class-sessions/{class_id}?from&to -> the class's sessions, newest day first; with from and to (days, both or neither) only those days', plus notFilled, the slot days without a form (issue 416, the rows behind the Class summary). A class that is missing, closed or out of the caller's reach answers 200 with no sessions (PHP does not say which classes exist).
// PHP: routes/reports.php route_reports_class_session_history (:1222, api_require_class_sessions_history :1174). Guard: reports:read with no target, then the dates (422). The query and its rules are domain/ClassSessionHistory.cs (shared with the download).

internal static class ReportClassSessionHistorySlice
{
    internal sealed record Answer(IReadOnlyList<ClassSessionHistory.Item> Sessions, string? From, string? To, IReadOnlyList<string>? NotFilled);

    public static IEndpointRouteBuilder MapReportClassSessionHistory(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/class-sessions/{class_id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string class_id, HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        if (!await permissions.CanAsync(caller, "reports:read", AccessTarget.None, ct))
        {
            return Refusals.NotPermitted();
        }

        var from = ReportMonths.Param(context, "from");
        var to = ReportMonths.Param(context, "to");
        var classId = ClassGuards.IdOf(class_id);
        if (from is null && to is null)
        {
            return Answered(new Answer(await ClassSessionHistory.LoadAsync(db, permissions, caller, classId, ct), null, null, null));
        }

        var fromDay = ReportDates.ParseDay(from ?? string.Empty);
        var toDay = ReportDates.ParseDay(to ?? string.Empty);
        if (fromDay is not { } first || toDay is not { } last || first > last)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, ReportDates.NotDates);
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var period = await ClassSessionHistory.LoadPeriodAsync(db, permissions, caller, classId, first, last, today, ct);
        return Answered(new Answer(period.Sessions, Day(first), Day(last), period.NotFilled));
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static IResult Answered(Answer answer) => Results.Json(answer, ClassesJson.Answers.ReportClassSessionHistory);
}
