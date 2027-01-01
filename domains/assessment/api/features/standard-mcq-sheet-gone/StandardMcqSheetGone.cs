using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqSheetGone;

// Slice: GET /standard-mcqs/sources and POST /standard-mcqs/update -> 410. The sheet stopped when the MCQ page went live (MCQT-R16); the routes stay for phones with an older app, which show the sentence. Contract: spec/api.yaml.
// Order: sign in (401), then 410. Reads and writes nothing.

internal static class StandardMcqSheetGoneSlice
{
    private const string Moved = "Standard MCQs are now kept in TSR, on the Standard MCQs page.";

    public static IEndpointRouteBuilder MapStandardMcqSheetGone(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/standard-mcqs/sources", Handle).RequireMember(createsMember: true);
        routes.MapPost("/standard-mcqs/update", Handle).RequireMember(createsMember: true);
        return routes;
    }

    private static IResult Handle(HttpContext context) =>
        context.GetCaller() is null ? Problem.Unauthenticated() : Problem.Detail(StatusCodes.Status410Gone, Moved);
}
