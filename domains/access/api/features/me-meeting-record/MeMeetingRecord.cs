using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingRecord;

// Slice: POST /me/meetings/{id}/record {marks: [{number, mark}], minutes} -> {meeting}. The body is the whole record, the same for a correction. Sign-in (401), body (422), then in one transaction:
// 404, 403 who may not record it, 409 cancelled or not yet started, the members' locks, 422/429/404 for who was not invited. The first record writes down who was invited;
// a correction keeps the old minutes and marks in the record of changes. Contract: spec/api.yaml.

internal static class MeMeetingRecordSlice
{
    private const string BadMarks = "marks must list each person once, with present, absent, excused or null.";
    private const string BadMinutes = "The minutes must be at most 20000 characters.";
    private const string OnlyPresent = "Somebody who was not invited can only be marked present.";
    private const string NotStarted = "This meeting has not started yet.";
    private const string Present = "present";
    private const int MaxMarks = 1000;

    public static IEndpointRouteBuilder MapMeMeetingRecord(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/me/meetings/{id}/record", HandleAsync).RequireMember(createsMember: true);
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

        var (request, invalid) = Read(body!);
        if (invalid is not null)
        {
            return invalid.ToResult();
        }

        await using var tx = await source.BeginAsync(ct);
        var (seen, missing) = await MeetingStore.OpenAsync(tx, caller.Token, AdminMembers.IdOf(id), ct);
        if (missing is not null)
        {
            return missing.ToResult();
        }

        if (Refuse(seen!, clock) is { } refused)
        {
            return refused.ToResult();
        }

        if (MeetingLookups.RefuseBatch(await UnknownAsync(tx, seen!.Row, request!, ct)) is { } batch)
        {
            return batch.ToResult();
        }

        var held = await GatherAsync(tx, seen.Row, request!, ct);
        if (await RefuseStrangersAsync(tx, limit, caller.Token, held.Strangers, ct) is { } unknown)
        {
            return unknown.ToResult();
        }

        await SaveAsync(tx, clock, seen.Row, request!, held, caller.UserId, ct);
        return await MeetingViews.CommitAsync(tx, clock, caller.Token, seen.Row.Id, ct);
    }

    private static Refusal? Refuse(SeenMeeting seen, TimeProvider clock) =>
        MeetingStore.RefuseRecord(seen)
        ?? MeetingStore.RefuseCancelled(seen.Row.Status)
        ?? (seen.Row.StartsAt > clock.GetUtcNow() ? new Refusal(StatusCodes.Status409Conflict, NotStarted) : null);

    private static Outcome<Request> Read(JsonBody body)
    {
        var minutes = MeetingInput.Text(body, "minutes", 20000, BadMinutes);
        if (minutes.Failed)
        {
            return Outcome<Request>.Fail(minutes.Refusal!);
        }

        var marks = Marks(body.Get("marks"));
        return marks is null ? MeetingInput.Invalid<Request>(BadMarks) : Outcome<Request>.Ok(new Request(marks, minutes.Value.Value));
    }

    private static Dictionary<int, string?>? Marks(JsonElement list)
    {
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > MaxMarks)
        {
            return null;
        }

        var marks = new Dictionary<int, string?>();
        foreach (var item in list.EnumerateArray())
        {
            if (!TryMark(item, out var number, out var mark) || !marks.TryAdd(number, mark))
            {
                return null;
            }
        }

        return marks;
    }

    private static bool TryMark(JsonElement item, out int number, out string? mark)
    {
        number = 0;
        mark = null;
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("number", out var who) || !item.TryGetProperty("mark", out var what))
        {
            return false;
        }

        if (who.ValueKind != JsonValueKind.Number || !who.TryGetInt32(out number) || number <= 0)
        {
            return false;
        }

        mark = what.ValueKind == JsonValueKind.String ? what.GetString() : null;
        return what.ValueKind == JsonValueKind.Null || mark is Present or "absent" or "excused";
    }

    // How many of the numbers sent are neither on the meeting nor of its team or group.
    private static async Task<int> UnknownAsync(DbTx tx, MeetingRow meeting, Request request, CancellationToken ct)
    {
        var known = (await MeetingPeople.ComputedAsync(tx, meeting.TeamId, meeting.GroupId, ct)).Select(p => p.Token)
            .Concat((await MeetingPeople.RowsAsync(tx, meeting.Id, ct)).Select(r => r.Token));
        return request.Marks.Keys.Except(known).Count();
    }

    // Everybody the record names, or who is already on it, is locked before anything is read of them for writing.
    private static async Task<Held> GatherAsync(DbTx tx, MeetingRow meeting, Request request, CancellationToken ct)
    {
        var first = meeting.Status == MeetingRights.Planned;
        var before = await MeetingPeople.RowsAsync(tx, meeting.Id, ct);
        int[] named = [.. request.Marks.Keys, .. before.Select(r => r.Token)];
        IReadOnlyList<Expected> expected = [];
        if (first)
        {
            expected = await MeetingPeople.LockedAsync(tx, meeting.TeamId, meeting.GroupId, named, ct);
        }
        else
        {
            await MeetingPeople.LockAsync(tx, named, ct);
        }

        var rows = await MeetingPeople.RowsAsync(tx, meeting.Id, ct);
        var invited = MeetingPeople.Invited(meeting.Status, expected, rows);
        var known = invited.Select(p => p.Token).ToHashSet();
        var strangers = request.Marks.Where(m => !known.Contains(m.Key)).ToList();
        return new Held(first, expected, invited, strangers);
    }

    // Who was not invited counts as a number lookup each, and must be a member.
    private static async Task<Refusal?> RefuseStrangersAsync(DbTx tx, MemberRateLimit limit, int caller, IReadOnlyList<KeyValuePair<int, string?>> strangers, CancellationToken ct)
    {
        if (strangers.Any(s => s.Value != Present))
        {
            return new Refusal(StatusCodes.Status422UnprocessableEntity, OnlyPresent);
        }

        foreach (var (number, _) in strangers)
        {
            if (MeetingLookups.Refuse(limit, caller) is { } tooMany)
            {
                return tooMany;
            }

            if (!await TeamPeople.ExistsAsync(tx, number, ct))
            {
                return new Refusal(StatusCodes.Status404NotFound, TeamPeople.NotFound);
            }
        }

        return null;
    }

    private static async Task SaveAsync(DbTx tx, TimeProvider clock, MeetingRow meeting, Request request, Held held, int by, CancellationToken ct)
    {
        if (held.First)
        {
            await MeetingPeople.WriteDownAsync(tx, [meeting.Id], held.Expected, ct);
        }

        await AddStrangersAsync(tx, clock, meeting.Id, held, by, ct);
        await MarkAsync(tx, clock, meeting.Id, request, held, by, ct);
        if (held.First)
        {
            await tx.ExecuteAsync(
                $"update access.meetings set status = 'held', minutes = {request.Minutes}, recorded_by = {by}, recorded_at = {clock.GetUtcNow()} where id = {meeting.Id}",
                ct);
            await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meeting.Id, "recorded", by), ct);
            return;
        }

        if (!string.Equals(meeting.Minutes, request.Minutes, StringComparison.Ordinal))
        {
            await tx.ExecuteAsync($"update access.meetings set minutes = {request.Minutes} where id = {meeting.Id}", ct);
            await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meeting.Id, "minutes_corrected", by, OldValue: meeting.Minutes, NewValue: request.Minutes), ct);
        }
    }

    // Those who came uninvited are written in; a correction that leaves one out takes them out again.
    private static async Task AddStrangersAsync(DbTx tx, TimeProvider clock, int meetingId, Held held, int by, CancellationToken ct)
    {
        foreach (var (number, _) in held.Strangers)
        {
            await tx.ExecuteAsync(
                $"""
                insert into access.meeting_people (meeting_id, token, invited) values ({meetingId}, {number}, 'uninvited')
                on conflict (meeting_id, token) do update set invited = 'uninvited'
                """,
                ct);
            if (!held.First)
            {
                await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meetingId, "person_added", by, number), ct);
            }
        }
    }

    private static async Task MarkAsync(DbTx tx, TimeProvider clock, int meetingId, Request request, Held held, int by, CancellationToken ct)
    {
        foreach (var person in held.Invited)
        {
            if (person.Invited == MeetingPeople.Uninvited && !request.Marks.ContainsKey(person.Token))
            {
                await tx.ExecuteAsync($"delete from access.meeting_people where meeting_id = {meetingId} and token = {person.Token}", ct);
                await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meetingId, "person_removed", by, person.Token), ct);
                continue;
            }

            await SetMarkAsync(tx, clock, meetingId, person.Token, person.Mark, request.Marks.GetValueOrDefault(person.Token), held.First ? null : by, ct);
        }

        foreach (var (number, mark) in held.Strangers)
        {
            await SetMarkAsync(tx, clock, meetingId, number, null, mark, null, ct);
        }
    }

    // correctedBy: who to record a changed mark for; null for a first mark, which is no correction.
    private static async Task SetMarkAsync(DbTx tx, TimeProvider clock, int meetingId, int token, string? old, string? mark, int? correctedBy, CancellationToken ct)
    {
        if (old == mark)
        {
            return;
        }

        await tx.ExecuteAsync($"update access.meeting_people set mark = {mark} where meeting_id = {meetingId} and token = {token}", ct);
        if (correctedBy is int by)
        {
            await MeetingStore.RecordAsync(tx, clock, new MeetingFact(meetingId, "mark_corrected", by, token, old, mark), ct);
        }
    }

    private sealed record Request(IReadOnlyDictionary<int, string?> Marks, string? Minutes);

    private sealed record Held(bool First, IReadOnlyList<Expected> Expected, IReadOnlyList<PersonRow> Invited, IReadOnlyList<KeyValuePair<int, string?>> Strangers);
}
