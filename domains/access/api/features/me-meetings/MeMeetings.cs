using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetings;

// Slice: GET /me/meetings?from=&to= -> {meetings}: those the caller is invited to, may change or may record, between two UTC days, at most 100 apart. Sign-in (401), 422. Contract: spec/api.yaml.

internal static class MeMeetingsSlice
{
    private const string BadDays = "Choose from and to dates at most 100 days apart.";
    private const int MaxDays = 100;

    public static IEndpointRouteBuilder MapMeMeetings(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/me/meetings", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var from = MeetingInput.DateOf(context.Request.Query["from"]);
        var to = MeetingInput.DateOf(context.Request.Query["to"]);
        if (from is not DateOnly first || to is not DateOnly last || last < first || last.DayNumber - first.DayNumber >= MaxDays)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, BadDays);
        }

        await using var read = await source.BeginAsync(ct);
        var seen = await MeetingStore.LoadAsync(read, caller.Token, null, Midnight(first), Midnight(last.AddDays(1)), ct);
        var now = clock.GetUtcNow();
        MeetingSummary[] mine = [.. seen.Where(s => s.Right.Invited || s.Right.Records).Select(s => MeetingViews.Summary(s, now))];
        return Results.Json(new MeetingsAnswer(mine), AccessJson.Answers.MeetingsAnswer);
    }

    private static DateTimeOffset Midnight(DateOnly day) => new(day, TimeOnly.MinValue, TimeSpan.Zero);
}
