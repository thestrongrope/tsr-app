using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqReviewers;

// Slice: GET /standard-mcqs/reviewers -> {reviewers: [{token, name}]}, everyone an MCQ can be assigned to, by name (MCQT-R17). Contract: spec/api.yaml.
// Order: standard-mcqs:update (401; 403, or 404 for a reviewer). Reads only.

internal static class StandardMcqReviewersSlice
{
    internal sealed record Body(IReadOnlyList<McqReviewer> Reviewers);

    public static IEndpointRouteBuilder MapStandardMcqReviewers(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/standard-mcqs/reviewers", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        return refusal
            ?? Results.Json(new Body(await McqAccess.ReviewersAsync(source, permissions, ct)), AssessmentJson.Answers.StandardMcqReviewers);
    }
}
