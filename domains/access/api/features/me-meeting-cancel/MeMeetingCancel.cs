using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingCancel;

// Slice: POST /me/meetings/{id}/cancel {reason, scope} -> {meeting}. Sign-in (401), body (422), then in one transaction: 404, 403 (with following, only who may change the meeting),
// 409 held or cancelled. The meeting is kept, with who was invited written down. Contract: spec/api.yaml.

internal static class MeMeetingCancelSlice
{
    private const string BadReason = "Give a reason of 1 to 500 characters.";

    public static IEndpointRouteBuilder MapMeMeetingCancel(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/me/meetings/{id}/cancel", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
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

        var reason = MeetingInput.Text(body!, "reason", 500, BadReason);
        var following = ScopeInput.Following(body!);
        if (reason.Value.Value is not { } why)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, BadReason);
        }

        if (following.Failed)
        {
            return following.Refusal!.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var (seen, missing) = await MeetingStore.OpenAsync(tx, caller.Token, AdminMembers.IdOf(id), ct);
        if (missing is not null)
        {
            return missing.ToResult();
        }

        var meeting = seen!.Row;
        var refused = (following.Value && meeting.Series is not null ? MeetingStore.RefuseChange(seen) : MeetingStore.RefuseRecord(seen))
            ?? MeetingStore.RefuseNotPlanned(meeting.Status);
        if (refused is not null)
        {
            return refused.ToResult();
        }

        var ids = following.Value ? await MeetingStore.FollowingAsync(tx, meeting, ct) : [meeting.Id];
        await MeetingStore.CancelAsync(tx, clock, ids, meeting.TeamId, meeting.GroupId, why, caller.UserId, ct);
        return await MeetingViews.CommitAsync(tx, clock, caller.Token, meeting.Id, ct);
    }
}
