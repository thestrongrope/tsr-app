using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingSchedule;

// Slice: POST /me/meetings -> {meeting} (the first date). Sign-in (401), body (422), then in one transaction: the team's row or the groups' lock, 404 for a team or group the caller is not in,
// 409 for a group with no lead, 403 who may not schedule, 422 who leads, 409 a time already taken. Each date of a repeat is written at once. Contract: spec/api.yaml.

internal static class MeMeetingScheduleSlice
{
    private const string OneOwner = "Choose a team or a group.";
    private const string NoLead = "HR must name a lead for this group before it can meet.";
    private const string NoGroup = "Group not found";

    public static IEndpointRouteBuilder MapMeMeetingSchedule(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/me/meetings", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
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

        var (request, invalid) = Read(body!, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
        if (invalid is not null)
        {
            return invalid.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        // Before the lock, so that somebody who may not schedule does not queue on it; and again under it.
        if (await RefuseAsync(tx, request!, caller.Token, ct) is { } refused)
        {
            return refused.ToResult();
        }

        await MeetingStore.LockOwnerAsync(tx, request!.TeamId, ct);
        if ((await RefuseAsync(tx, request, caller.Token, ct) ?? await RefuseLeaderAsync(tx, request, ct)) is { } late)
        {
            return late.ToResult();
        }

        var first = await InsertAsync(tx, clock, request, caller.UserId, ct);
        return first is int id
            ? await MeetingViews.CommitAsync(tx, clock, caller.Token, id, ct)
            : Problem.Detail(StatusCodes.Status409Conflict, MeetingStore.Taken);
    }

    private static Outcome<Request> Read(JsonBody body, DateOnly today)
    {
        var teamId = IdOf(body, "team_id");
        var groupId = IdOf(body, "group_id");
        if (teamId is null == groupId is null)
        {
            return MeetingInput.Invalid<Request>(OneOwner);
        }

        var fields = MeetingInput.Fields(body, today, all: true);
        if (fields.Failed)
        {
            return Outcome<Request>.Fail(fields.Refusal!);
        }

        var dates = MeetingInput.Dates(body, fields.Value!.Date!.Value, today);
        return dates.Failed
            ? Outcome<Request>.Fail(dates.Refusal!)
            : Outcome<Request>.Ok(new Request(teamId, groupId, fields.Value, dates.Value!));
    }

    private static int? IdOf(JsonBody body, string field)
    {
        var value = body.Get(field);
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var id) && id > 0 ? id : null;
    }

    private static async Task<Refusal?> RefuseAsync(DbTx tx, Request request, int token, CancellationToken ct)
    {
        var expected = await MeetingPeople.ComputedAsync(tx, request.TeamId, request.GroupId, ct);
        var lead = request.GroupId is int groupId ? await tx.ScalarAsync<int>($"select lead_token from access.team_groups where id = {groupId} and closed_at is null", ct) : null;
        var position = request.TeamId is int teamId ? await StandInStore.PositionAsync(tx, teamId, token, ct) : null;
        var right = MeetingRights.Of(new MeetingFacts(
            MeetingRights.Planned, request.TeamId is not null, position, request.GroupId is not null, expected.Any(p => p.Token == token), lead == token, false, null));
        if (!right.Sees)
        {
            return new Refusal(StatusCodes.Status404NotFound, request.TeamId is null ? NoGroup : TeamStore.NotFound);
        }

        if (request.GroupId is not null && lead is null)
        {
            return new Refusal(StatusCodes.Status409Conflict, NoLead);
        }

        return right.Changes ? null : MeetingStore.MayNotChange(request.TeamId);
    }

    // Whoever is named to lead is invited: under their lock, so that a deletion cannot complete between this and the insert.
    private static async Task<Refusal?> RefuseLeaderAsync(DbTx tx, Request request, CancellationToken ct)
    {
        if (request.Fields.LedBy.Value is not int leader)
        {
            return null;
        }

        await MemberLock.TakeAsync(tx, leader, ct);
        var expected = await MeetingPeople.ComputedAsync(tx, request.TeamId, request.GroupId, ct);
        return expected.Any(p => p.Token == leader) ? null : new Refusal(StatusCodes.Status422UnprocessableEntity, MeetingInput.BadLeader);
    }

    // The id of the first date, or null when one of the dates is already taken (the transaction is then dropped).
    private static async Task<int?> InsertAsync(DbTx tx, TimeProvider clock, Request request, int by, CancellationToken ct)
    {
        var fields = request.Fields;
        var zone = MeetingViews.ZoneOf(fields.Timezone!);
        var series = request.Dates.Count > 1 ? Guid.NewGuid().ToString() : null;
        var ids = new List<int>();
        foreach (var date in request.Dates)
        {
            var startsAt = WallClock.At(date.ToDateTime(fields.Time!.Value), zone);
            var id = await tx.ScalarAsync<int>(
                $"""
                insert into access.meetings (team_id, group_id, series, starts_at, timezone, length_minutes, place, link, agenda, led_by, status, created_by, created_at)
                values ({request.TeamId}, {request.GroupId}, {series}::uuid, {startsAt}, {fields.Timezone}, {fields.Length}, {fields.Place.Value}, {fields.Link.Value},
                        {fields.Agenda.Value}, {fields.LedBy.Value}, 'planned', {by}, {clock.GetUtcNow()})
                on conflict do nothing
                returning id
                """,
                ct);
            if (id is not int added)
            {
                return null;
            }

            await MeetingStore.RecordAsync(tx, clock, new MeetingFact(added, "scheduled", by), ct);
            ids.Add(added);
        }

        return ids[0];
    }

    private sealed record Request(int? TeamId, int? GroupId, MeetingFields Fields, IReadOnlyList<DateOnly> Dates);
}
