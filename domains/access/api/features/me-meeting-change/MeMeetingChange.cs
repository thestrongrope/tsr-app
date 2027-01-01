using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.MeMeetingChange;

// Slice: PATCH /me/meetings/{id} {fields, scope: one|following} -> {meeting}. Sign-in (401), body (422), then in one transaction: 404, 403 who may not change it, 409 held or cancelled,
// 422 who leads, 409 a time already taken. Each changed fact of each date is recorded; a value that stays writes nothing. Contract: spec/api.yaml.

internal static class MeMeetingChangeSlice
{
    private const string Nothing = "Nothing to change.";
    private const string NotOnEach = "Choose somebody invited to each of these meetings to lead them.";
    private const string Fixed = "The team, the group and the repeat cannot be changed.";

    public static IEndpointRouteBuilder MapMeMeetingChange(this IEndpointRouteBuilder routes)
    {
        routes.MapPatch("/me/meetings/{id}", HandleAsync).RequireMember(createsMember: true);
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

        var (request, invalid) = Read(body!, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime));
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

        if ((MeetingStore.RefuseChange(seen!) ?? MeetingStore.RefuseNotPlanned(seen!.Row.Status)) is { } refused)
        {
            return refused.ToResult();
        }

        var ids = request!.Following ? await MeetingStore.FollowingAsync(tx, seen!.Row, ct) : [seen!.Row.Id];
        await LockLeadersAsync(tx, ids, request.Fields.LedBy.Value, ct);
        if (await RefuseLeaderAsync(tx, seen.Row, ids, request.Fields.LedBy.Value, ct) is { } stranger)
        {
            return stranger.ToResult();
        }

        try
        {
            await ApplyAsync(tx, clock, seen.Row, ids, request.Fields, caller.UserId, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, MeetingStore.Taken);
        }

        return await MeetingViews.CommitAsync(tx, clock, caller.Token, seen.Row.Id, ct);
    }

    private static Outcome<Request> Read(JsonBody body, DateOnly today)
    {
        if (body.Has("team_id") || body.Has("group_id") || body.Has("repeat"))
        {
            return MeetingInput.Invalid<Request>(Fixed);
        }

        var following = ScopeInput.Following(body);
        if (following.Failed)
        {
            return Outcome<Request>.Fail(following.Refusal!);
        }

        var fields = MeetingInput.Fields(body, today, all: false);
        if (fields.Failed)
        {
            return Outcome<Request>.Fail(fields.Refusal!);
        }

        return fields.Value!.Nothing ? MeetingInput.Invalid<Request>(Nothing) : Outcome<Request>.Ok(new Request(fields.Value, following.Value));
    }

    // Invited to each date they are to lead: somebody added by hand is on one date only.
    private static async Task<Refusal?> RefuseLeaderAsync(DbTx tx, MeetingRow meeting, int[] ids, int? leader, CancellationToken ct)
    {
        if (leader is not int token)
        {
            return null;
        }

        var expected = await MeetingPeople.ComputedAsync(tx, meeting.TeamId, meeting.GroupId, ct);
        foreach (var id in ids)
        {
            var invited = MeetingPeople.Invited(meeting.Status, expected, await MeetingPeople.RowsAsync(tx, id, ct));
            if (!invited.Any(p => p.Token == token))
            {
                return new Refusal(StatusCodes.Status422UnprocessableEntity, ids.Length == 1 ? MeetingInput.BadLeader : NotOnEach);
            }
        }

        return null;
    }

    // The new leader and those named now, whose numbers may go into the record of changes: locked together, before the dates are read for writing.
    private static async Task LockLeadersAsync(DbTx tx, int[] ids, int? leader, CancellationToken ct)
    {
        var named = await tx.ListAsync($"""select coalesce(led_by, 0) as "LedBy" from access.meetings where id = any({ids})""", row => row.Int("LedBy"), ct);
        await MeetingPeople.LockAsync(tx, [.. named, leader ?? 0], ct);
    }

    private static async Task ApplyAsync(DbTx tx, TimeProvider clock, MeetingRow anchor, int[] ids, MeetingFields fields, int by, CancellationToken ct)
    {
        var from = DateOnly.FromDateTime(MeetingViews.LocalOf(anchor.StartsAt, anchor.Timezone));
        var days = fields.Date is DateOnly date ? date.DayNumber - from.DayNumber : 0;
        var targets = await tx.ListAsync(
            $"""
            select id as "Id", starts_at as "StartsAt", timezone::text as "Timezone", length_minutes as "Length", place::text as "Place", link::text as "Link",
                   agenda::text as "Agenda", led_by as "LedBy"
            from access.meetings where id = any({ids})
            order by starts_at
            """,
            row => new State(row.Int("Id"), row.Instant("StartsAt"), row.Text("Timezone"), row.Int("Length"), row.TextOrNull("Place"), row.TextOrNull("Link"), row.TextOrNull("Agenda"), row.IntOrNull("LedBy")),
            ct);

        // A repeat moved later is written latest first, so that no date lands on one not yet moved.
        var later = days > 0 || (days == 0 && Changed(targets[0], fields, 0).StartsAt > targets[0].StartsAt);
        foreach (var old in later ? Enumerable.Reverse(targets) : targets)
        {
            await WriteAsync(tx, clock, old, Changed(old, fields, days), by, ct);
        }
    }

    // Each date keeps its own local time unless one is sent, and moves by the same number of days as the one that was changed.
    private static State Changed(State old, MeetingFields fields, int days)
    {
        var zone = fields.Timezone ?? old.Timezone;
        var local = MeetingViews.LocalOf(old.StartsAt, old.Timezone);
        var date = DateOnly.FromDateTime(local).AddDays(days);
        var time = fields.Time ?? TimeOnly.FromDateTime(local);
        var moved = fields.Date is not null || fields.Time is not null || fields.Timezone is not null;
        return old with
        {
            StartsAt = moved ? WallClock.At(date.ToDateTime(time), MeetingViews.ZoneOf(zone)) : old.StartsAt,
            Timezone = zone,
            Length = fields.Length ?? old.Length,
            Place = fields.Place.Given ? fields.Place.Value : old.Place,
            Link = fields.Link.Given ? fields.Link.Value : old.Link,
            Agenda = fields.Agenda.Given ? fields.Agenda.Value : old.Agenda,
            LedBy = fields.LedBy.Given ? fields.LedBy.Value : old.LedBy,
        };
    }

    private static async Task WriteAsync(DbTx tx, TimeProvider clock, State old, State now, int by, CancellationToken ct)
    {
        var facts = Facts(old, now, by);
        if (facts.Count == 0)
        {
            return;
        }

        await tx.ExecuteAsync(
            $"""
            update access.meetings set starts_at = {now.StartsAt}, timezone = {now.Timezone}, length_minutes = {now.Length}, place = {now.Place},
              link = {now.Link}, agenda = {now.Agenda}, led_by = {now.LedBy}
            where id = {now.Id}
            """,
            ct);
        foreach (var fact in facts)
        {
            await MeetingStore.RecordAsync(tx, clock, fact, ct);
        }
    }

    // A member number goes only into the token column, never into the old or new text.
    private static List<MeetingFact> Facts(State old, State now, int by)
    {
        (string Change, string? Old, string? New)[] values =
        [
            ("starts_at", Instant(old.StartsAt), Instant(now.StartsAt)),
            ("timezone", old.Timezone, now.Timezone),
            ("length_minutes", old.Length.ToString(CultureInfo.InvariantCulture), now.Length.ToString(CultureInfo.InvariantCulture)),
            ("place", old.Place, now.Place),
            ("link", old.Link, now.Link),
            ("agenda", old.Agenda, now.Agenda),
        ];
        var facts = values
            .Where(v => !string.Equals(v.Old, v.New, StringComparison.Ordinal))
            .Select(v => new MeetingFact(now.Id, v.Change, by, OldValue: v.Old, NewValue: v.New))
            .ToList();
        if (old.LedBy != now.LedBy && old.LedBy is int before)
        {
            facts.Add(new MeetingFact(now.Id, "led_by_removed", by, before));
        }

        if (old.LedBy != now.LedBy && now.LedBy is int after)
        {
            facts.Add(new MeetingFact(now.Id, "led_by_set", by, after));
        }

        return facts;
    }

    private static string Instant(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private sealed record Request(MeetingFields Fields, bool Following);

    private sealed record State(int Id, DateTimeOffset StartsAt, string Timezone, int Length, string? Place, string? Link, string? Agenda, int? LedBy);
}
