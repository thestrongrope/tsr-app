using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeeting;

// Slice: GET /me/meetings/{id} -> {meeting}. Sign-in (401), 404 "Meeting not found" for one the caller has no part in, as for an unknown one. Contract: spec/api.yaml.

internal static class MeMeetingSlice
{
    public static IEndpointRouteBuilder MapMeMeeting(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/me/meetings/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        await using var read = await source.BeginAsync(ct);
        var seen = await MeetingStore.FindAsync(read, caller.Token, AdminMembers.IdOf(id), ct);
        return seen is null
            ? Problem.Detail(StatusCodes.Status404NotFound, MeetingStore.NotFound)
            : MeetingViews.Answer(await MeetingViews.DetailAsync(read, clock, caller.Token, seen, ct));
    }
}
