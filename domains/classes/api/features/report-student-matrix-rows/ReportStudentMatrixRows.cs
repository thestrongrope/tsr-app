using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Features.ReportStudentMatrixRows;

// Slice: GET /reports/student-matrix/{token}/rows?class_id&from&to&students=own -> the sessions, MCQs and sessions taught behind one student's figures on the Student Matrix (StudentRows.Answer).
// Guard and queries: domain/StudentMatrix.cs, beside the counts. New API only. Contract: spec/api.yaml.

internal static class ReportStudentMatrixRowsSlice
{
    public static IEndpointRouteBuilder MapReportStudentMatrixRows(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/reports/student-matrix/{token}/rows", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string token, HttpContext context, NpgsqlDataSource db, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (rows, refusal) = await StudentMatrix.OpenRowsAsync(context, db, permissions, caller, ClassGuards.TokenOf(token), clock, ct);
        return refusal ?? Results.Json(rows!, ClassesJson.Answers.ReportStudentRows);
    }
}
