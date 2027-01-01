using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingPersonRemove;

// Slice: DELETE /me/meetings/{id}/people/{number} -> {meeting}. Sign-in (401), then in one transaction: 404, 403 who may not change it, 409 held or cancelled, the member's lock,
// 404 "They are not invited to this meeting.". The team or group is unchanged. Contract: spec/api.yaml.

internal static class MeMeetingPersonRemoveSlice
{
    private const string NotInvited = "They are not invited to this meeting.";

    public static IEndpointRouteBuilder MapMeMeetingPersonRemove(this IEndpointRouteBuilder routes)
    {
        routes.MapDelete("/me/meetings/{id}/people/{number}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, string number, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        await using var tx = await source.BeginAsync(ct);
        var (seen, missing) = await MeetingStore.OpenAsync(tx, caller.Token, AdminMembers.IdOf(id), ct);
        if (missing is not null)
        {
            return missing.ToResult();
        }

        var refused = MeetingStore.RefuseChange(seen!)
            ?? MeetingStore.RefuseNotPlanned(seen!.Row.Status)
            ?? await RemoveAsync(tx, clock, seen.Row, AdminMembers.TokenOf(number), caller.UserId, ct);
        return refused is not null ? refused.ToResult() : await MeetingViews.CommitAsync(tx, clock, caller.Token, seen!.Row.Id, ct);
    }

    private static async Task<Refusal?> RemoveAsync(DbTx tx, TimeProvider clock, MeetingRow meeting, int number, int by, CancellationToken ct)
    {
        await MeetingPeople.LockAsync(tx, [number], ct);
        var expected = await MeetingPeople.ComputedAsync(tx, meeting.TeamId, meeting.GroupId, ct);
        var invited = MeetingPeople.Invited(meeting.Status, expected, await MeetingPeople.RowsAsync(tx, meeting.Id, ct));
        if (!invited.Any(p => p.Token == number))
        {
            return new Refusal(StatusCodes.Status404NotFound, NotInvited);
        }

        // A person of the team or group stays off by a row that says so; a guest's row just goes.
        if (expected.Any(p => p.Token == number))
        {
            await tx.ExecuteAsync(
                $"""
                insert into access.meeting_people (meeting_id, token, invited) values ({meeting.Id}, {number}, 'taken_off')
                on conflict (meeting_id, token) do update set invited = 'taken_off'
                """,
                ct);
        }
        else
        {
            await tx.ExecuteAsync($"delete from access.meeting_people where meeting_id = {meeting.Id} and token = {number}", ct);
        }

        await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meeting.Id, "person_removed", by, number), ct);
        return null;
    }
}
