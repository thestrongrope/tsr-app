using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingPerson;

// Slice: GET /me/meetings/{id}/person?number= -> {name}: the name behind one whole member number, and nothing else. Sign-in (401), then 404 for the meeting, 403 who may not record it,
// 429, 404 "Member not found" (not a whole number, unknown, deleted or 0). Contract: spec/api.yaml.

internal static class MeMeetingPersonSlice
{
    public static IEndpointRouteBuilder MapMeMeetingPerson(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/me/meetings/{id}/person", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, MemberRateLimit limit, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        await using var read = await source.BeginAsync(ct);
        var seen = await MeetingStore.FindAsync(read, caller.Token, AdminMembers.IdOf(id), ct);
        if (seen is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, MeetingStore.NotFound);
        }

        if ((MeetingStore.RefuseRecord(seen) ?? MeetingLookups.Refuse(limit, caller.Token)) is { } refused)
        {
            return refused.ToResult();
        }

        // A whole number only: digits, nothing cut off or rounded.
        if (!int.TryParse(context.Request.Query["number"], NumberStyles.None, CultureInfo.InvariantCulture, out var number) || !await TeamPeople.ExistsAsync(read, number, ct))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, TeamPeople.NotFound);
        }

        var names = await MeetingViews.NamesAsync(read, [number], ct);
        return Results.Json(new MeetingPersonName(names[number]), AccessJson.Answers.MeetingPersonName);
    }
}
