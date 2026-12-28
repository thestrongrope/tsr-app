using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportClassSessions;

// Slice: GET /reports/class-sessions?gender&level -> every active class the caller reaches with how many sessions it has recorded and what the last one covered. Contract: spec/api.yaml.
// PHP: routes/reports.php route_reports_class_sessions (:1141, api_require_class_sessions_report :1123). The query and its rules are domain/SessionOverview.cs (shared with the saved report).
// Copied: a missing level reads "", a class with no session has null for every "last" field, "levels" are read before "level" narrows the list.

internal static class ReportClassSessionsSlice
{
    internal sealed record Item(
        int ClassId, string Class, string Level, string? Teacher, int TotalSessions, string? LastDate, string? LastQuran, string? LastArabic, string? LastAqaed, string? LastAhkam, string? LastAkhlaq, string? LastOther);

    internal sealed record Answer(int Gender, IReadOnlyList<string> Levels, IReadOnlyList<Item> Classes);

    public static IEndpointRouteBuilder MapReportClassSessions(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/class-sessions", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource db, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (scope, refusal) = await ReportScope.OpenAsync(context, permissions, caller, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var ids = await scope!.ClassIdsAsync(db, 0, ct);
        var rows = await SessionOverview.RowsAsync(db, ids, ct);
        var level = ReportScope.LevelOf(context);
        var items = rows.Where(r => level.Length == 0 || PhpCast.Str(r.Level) == level).Select(ToItem).ToList();
        return Results.Json(new Answer(scope.Gender, [.. rows.Select(r => PhpCast.Str(r.Level)).Distinct()], items), ClassesJson.Answers.ReportClassSessions);
    }

    private static Item ToItem(SessionOverview.Row row)
    {
        return new Item(
            row.Id, row.Code, PhpCast.Str(row.Level), PhpCast.StrOrNull(row.Teacher), row.Total, row.LastOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            PhpCast.StrOrNull(row.Quran), PhpCast.StrOrNull(row.Arabic), PhpCast.StrOrNull(row.Aqaed), PhpCast.StrOrNull(row.Ahkam), PhpCast.StrOrNull(row.Akhlaq), PhpCast.StrOrNull(row.Other));
    }
}
