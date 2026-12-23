using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportStudentsRows;

// Slice: GET /reports/students/{token}/rows?class_id&gender&from&to -> the sessions, MCQs and recitation behind one student's figures on the student performance report (StudentRows.Answer).
// Guard and queries: domain/StudentsReport.cs, beside the counts. New API only. Contract: spec/api.yaml.

internal static class ReportStudentsRowsSlice
{
    public static IEndpointRouteBuilder MapReportStudentsRows(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/students/{token}/rows", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string token, HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var (rows, refusal) = await StudentsReport.OpenRowsAsync(context, db, permissions, caller, ClassGuards.TokenOf(token), today, ct);
        return refusal ?? Results.Json(rows!, ClassesJson.Answers.ReportStudentRows);
    }
}
