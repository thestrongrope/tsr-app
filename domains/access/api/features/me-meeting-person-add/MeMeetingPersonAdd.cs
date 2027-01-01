using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingPersonAdd;

// Slice: POST /me/meetings/{id}/people {number} -> {meeting}. Sign-in (401), body (422), then in one transaction: 404, 403 who may not change it, 409 held or cancelled, 429,
// the member's lock, 404 "Member not found", 409 already invited. Either side may be a guest. Contract: spec/api.yaml.

internal static class MeMeetingPersonAddSlice
{
    private const string BadNumber = "number must be a member number.";
    private const string Already = "They are already invited.";

    public static IEndpointRouteBuilder MapMeMeetingPersonAdd(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/me/meetings/{id}/people", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        string id, HttpContext context, NpgsqlDataSource source, MemberRateLimit limit, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var value = body!.Get("number");
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var number))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, BadNumber);
        }

        await using var tx = await source.BeginAsync(ct);
        var (seen, missing) = await MeetingStore.OpenAsync(tx, caller.Token, AdminMembers.IdOf(id), ct);
        if (missing is not null)
        {
            return missing.ToResult();
        }

        var refused = MeetingStore.RefuseChange(seen!)
            ?? MeetingStore.RefuseNotPlanned(seen!.Row.Status)
            ?? MeetingLookups.Refuse(limit, caller.Token)
            ?? await AddAsync(tx, clock, seen.Row, number, caller.UserId, ct);
        return refused is not null ? refused.ToResult() : await MeetingViews.CommitAsync(tx, clock, caller.Token, seen!.Row.Id, ct);
    }

    private static async Task<Refusal?> AddAsync(DbTx tx, TimeProvider clock, MeetingRow meeting, int number, int by, CancellationToken ct)
    {
        await MeetingPeople.LockAsync(tx, [number], ct);
        if (!await TeamPeople.ExistsAsync(tx, number, ct))
        {
            return new Refusal(StatusCodes.Status404NotFound, TeamPeople.NotFound);
        }

        var expected = await MeetingPeople.ComputedAsync(tx, meeting.TeamId, meeting.GroupId, ct);
        var invited = MeetingPeople.Invited(meeting.Status, expected, await MeetingPeople.RowsAsync(tx, meeting.Id, ct));
        if (invited.Any(p => p.Token == number))
        {
            return new Refusal(StatusCodes.Status409Conflict, Already);
        }

        // Somebody of the team or group who was taken off only loses that mark; anybody else is written in by hand.
        if (expected.Any(p => p.Token == number))
        {
            await tx.ExecuteAsync($"delete from access.meeting_people where meeting_id = {meeting.Id} and token = {number}", ct);
        }
        else
        {
            await tx.ExecuteAsync(
                $"""
                insert into access.meeting_people (meeting_id, token, invited) values ({meeting.Id}, {number}, 'by_hand')
                on conflict (meeting_id, token) do update set invited = 'by_hand'
                """,
                ct);
        }

        await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meeting.Id, "person_added", by, number), ct);
        return null;
    }
}
