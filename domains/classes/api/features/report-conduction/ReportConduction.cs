using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportConduction;

// Slice: GET /reports/conduction?gender&year&week&level -> the week's conduction of every class the caller reaches and the figures over the weeks around it. Contract: spec/api.yaml.
// PHP: routes/reports.php route_reports_conduction (:100, api_require_conduction_report :66), models/mis.php conductionReport. Queries: the class ids of the scope, then one for the rows. The rows and their narrowing to a level
// are domain/ConductionReport.cs (shared with the download).
// Added for the app (PHP has none): rows (every week row behind the class figures, each with its week's days and, where the caller's sessions:update reach holds the class, the session whose names
// GET /classes/{id}/conduction/{session_id} answers), periodFrom and periodTo (the days counted).
// Quirks copied: a class that held two sessions in a week has two week rows (and counts twice); weekOf is the dates of the last row of the week; "level" narrows by exact name after the figures.

internal static class ReportConductionSlice
{
    internal sealed record WeekRef(int Year, int Week);

    internal sealed record ClassItem(
        string Level, string Gender, string Class, string? Teacher, int Expected, int Conducted, int NotFilled, int NotConducted, int Students, int Attendance,
        int PercentNotFilled, int PercentConduction, int PercentAttendance);

    internal sealed record ConductionWindowRow(
        int ClassId, string Level, string Class, string? Teacher, string Status, string? ConductedOn, string? Reason, int? Duration, int? Attendance, int Registered, int Extra,
        string From, string To, int? AttendanceSessionId);

    internal sealed record WeekItem(
        int ClassId, string Level, string Class, string? Teacher, string Status, string? ConductedOn, string? Reason, int? Duration, int? Attendance, int Registered, int Extra);

    internal sealed record Answer(
        int Gender, int Year, int Week, WeekRef? Previous, WeekRef? Next, string WeekOf, string SummaryStart, string SummaryEnd,
        IReadOnlyList<string> Levels, IReadOnlyList<ClassItem> Classes, IReadOnlyList<WeekItem> LastWeek,
        string PeriodFrom, string PeriodTo, IReadOnlyList<ConductionWindowRow> Rows);

    public static IEndpointRouteBuilder MapReportConduction(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/conduction", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var (report, refusal) = await ConductionReport.OpenAsync(context, db, permissions, caller, today, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var shaped = ConductionReport.Shape(report!, ReportScope.LevelOf(context));
        var namesReach = await permissions.ReachAsync(caller, "sessions:update", ct);
        var (previous, next) = ReportCalendar.Neighbours(report!.Year, report.Week, today);

        return Results.Json(new Answer(
            report.Gender, report.Year, report.Week, Ref(previous), Ref(next), shaped.WeekOf, shaped.SummaryStart, shaped.SummaryEnd,
            shaped.Levels, [.. shaped.Classes.Select(ToItem)], [.. shaped.LastWeek.Select(ToWeek)],
            Day(report.WindowStart), Day(report.WindowEnd), [.. shaped.Rows.Select(r => ToRow(r, report.Gender, namesReach))]), ClassesJson.Answers.ReportConduction);
    }

    private static WeekRef? Ref(ReportCalendar.Week? week) => week is { } w ? new WeekRef(w.Year, w.Number) : null;

    private static ClassItem ToItem(ConductionReport.ClassFigures f) =>
        new(f.Level, f.Gender, f.Class, PhpCast.StrOrNull(f.Teacher), f.Expected, f.Conducted, f.NotFilled, f.NotConducted, f.Students, f.Attendance, f.PercentNotFilled, f.PercentConduction, f.PercentAttendance);

    private static WeekItem ToWeek(ConductionReport.Row r) =>
        new(r.Id, r.Level, r.Class, PhpCast.StrOrNull(r.Teacher), r.Conducted, r.ConductedOn is { } on ? Day(on) : null, PhpCast.StrOrNull(r.Reason), r.Duration, r.Attendance, r.Registered ?? 0, r.Extra ?? 0);

    private static ConductionWindowRow ToRow(ConductionReport.Row r, int gender, Reach reach)
    {
        var week = ToWeek(r);
        return new(
            week.ClassId, week.Level, week.Class, week.Teacher, week.Status, week.ConductedOn, week.Reason, week.Duration, week.Attendance, week.Registered, week.Extra,
            Day(r.From), Day(r.To), ConductionReport.AttendanceSessionId(r, gender, reach));
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
