using System.Text.Json;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>A class's weekly times, through the schedule route's writer so that a kept slot keeps its id and topics; and closing, through the deactivation route's.</summary>
internal sealed partial class ClassChangeSteps
{
    private sealed record Slot(int Id, int Day, int Hour, int Minute, string Timezone, bool Topics)
    {
        public ClassTime Time => ClassChangeLines.TimeOf(Day, Hour, Minute, Timezone);
    }

    // A slot of the week as it will be: Id is the slot it keeps, null for a new one.
    private sealed record Wanted(int? Id, int Day, int Hour, int Minute, string Timezone);

    private async Task<Result<ChangeLine>> TimesAsync(ClassChangeAsk ask)
    {
        var id = ask.ClassId!.Value;
        if (await ClassGuards.FindActiveClassAsync(tx, id, ct) is null)
        {
            return Result.Fail<ChangeLine>(Refusals.ClassNotFoundDetail);
        }

        var head = await HeadAsync(id);
        var now = await SlotsAsync(id);
        var wanted = Week(ask, head.Code, now);
        if (!wanted.IsSuccess)
        {
            return Result.Fail<ChangeLine>(wanted.Error!);
        }

        var slots = ScheduleInput.Parse(ToJson(wanted.Value!), topicIds: null);
        if (!slots.IsSuccess)
        {
            return Result.Fail<ChangeLine>(ClassChangeAsks.WithZones(slots.Error!));
        }

        string[] was = [.. now.Select(s => ClassChangeLines.Words(s.Time))];
        string[] will = [.. wanted.Value!.OrderBy(s => s.Day).ThenBy(s => s.Hour).ThenBy(s => s.Minute)
            .Select(s => ClassChangeLines.Words(ClassChangeLines.TimeOf(s.Day, s.Hour, s.Minute, s.Timezone)))];
        if (was.SequenceEqual(will, StringComparer.Ordinal))
        {
            return Nothing(head);
        }

        var removed = now.Where(s => wanted.Value!.All(w => w.Id != s.Id)).ToList();
        var stopped = await StoppedAsync(removed);
        await ClassWrites.ReplaceScheduleAsync(tx, clock, id, slots.Value!, by, ct);
        return Result.Ok(ClassChangeLines.Times(head.Words, head.Teacher, was, will, stopped, removed.Any(s => s.Topics)));
    }

    // Each removed time that has reminders still to be sent, with how many.
    private async Task<List<(ClassTime Time, int Reminders)>> StoppedAsync(IReadOnlyList<Slot> removed)
    {
        var stopped = new List<(ClassTime, int)>();
        foreach (var slot in removed)
        {
            var count = await tx.ScalarAsync<int>(
                $"""select count(*)::int as "Value" from notifications.v_class_reminders where class_schedule_id = {slot.Id} and kind = 'REMINDER' and active""", ct) ?? 0;
            if (count > 0)
            {
                stopped.Add((slot.Time, count));
            }
        }

        return stopped;
    }

    private static Result<List<Wanted>> Week(ClassChangeAsk ask, string code, IReadOnlyList<Slot> now) => ask.Action switch
    {
        ClassChangeAsks.AddTime => Added(ask.Get("time"), now),
        ClassChangeAsks.RemoveTime => Removed(ask.Get("time"), code, now),
        ClassChangeAsks.MoveTime => Moved(ask, code, now),
        _ => Replaced(ask.Get("times"), code, now),
    };

    private static Wanted Keep(Slot s) => new(s.Id, s.Day, s.Hour, s.Minute, s.Timezone);

    private static Wanted New(ScheduleInput.Slot s, int? keeps = null) => new(keeps, s.Day, s.Hour, s.Minute, s.Timezone);

    private static Result<List<Wanted>> Added(JsonElement time, IReadOnlyList<Slot> now)
    {
        var added = One(time);
        return added.IsSuccess ? Result.Ok<List<Wanted>>([.. now.Select(Keep), New(added.Value!)]) : Result.Fail<List<Wanted>>(added.Error!);
    }

    private static Result<List<Wanted>> Removed(JsonElement time, string code, IReadOnlyList<Slot> now)
    {
        var at = Find(time, code, now);
        return at.IsSuccess ? Result.Ok<List<Wanted>>([.. now.Where(s => s.Id != at.Value!.Id).Select(Keep)]) : Result.Fail<List<Wanted>>(at.Error!);
    }

    private static Result<List<Wanted>> Moved(ClassChangeAsk ask, string code, IReadOnlyList<Slot> now)
    {
        var from = Find(ask.Get("from"), code, now);
        if (!from.IsSuccess)
        {
            return Result.Fail<List<Wanted>>(from.Error!);
        }

        var to = One(ask.Get("to"));
        return to.IsSuccess
            ? Result.Ok<List<Wanted>>([.. now.Select(s => s.Id == from.Value!.Id ? New(to.Value!, s.Id) : Keep(s))])
            : Result.Fail<List<Wanted>>(to.Error!);
    }

    // The whole week: a time that is there keeps its slot.
    private static Result<List<Wanted>> Replaced(JsonElement times, string code, IReadOnlyList<Slot> now)
    {
        var slots = ClassChangeAsks.SlotsOf(times);
        if (!slots.IsSuccess)
        {
            return Result.Fail<List<Wanted>>(slots.Error!);
        }

        var read = ScheduleInput.Parse(Element(slots.Value), topicIds: null);
        if (!read.IsSuccess)
        {
            return Result.Fail<List<Wanted>>(ClassChangeAsks.WithZones(read.Error!));
        }

        var free = now.ToList();
        var week = new List<Wanted>();
        foreach (var time in read.Value!)
        {
            var same = now.Where(s => Same(s, time)).ToList();
            if (same.Count > 1)
            {
                return Result.Fail<List<Wanted>>(Twice(code, same[0].Time));
            }

            var kept = same.Count == 1 && free.Remove(same[0]) ? same[0].Id : (int?)null;
            week.Add(New(time, kept));
        }

        return Result.Ok(week);
    }

    // One time as the schedule route reads a slot.
    private static Result<ScheduleInput.Slot> One(JsonElement time)
    {
        var slot = ClassChangeAsks.SlotOf(time);
        if (!slot.IsSuccess)
        {
            return Result.Fail<ScheduleInput.Slot>(slot.Error!);
        }

        var read = ScheduleInput.Parse(Element(new JsonArray(slot.Value)), topicIds: null);
        return read.IsSuccess ? Result.Ok(read.Value![0]) : Result.Fail<ScheduleInput.Slot>(ClassChangeAsks.WithZones(read.Error!));
    }

    // The one slot at this time; never the first of two.
    private static Result<Slot> Find(JsonElement time, string code, IReadOnlyList<Slot> now)
    {
        var read = One(time);
        if (!read.IsSuccess)
        {
            return Result.Fail<Slot>(read.Error!);
        }

        var wanted = read.Value!;
        var same = now.Where(s => Same(s, wanted)).ToList();
        var words = ClassChangeLines.TimeOf(wanted.Day, wanted.Hour, wanted.Minute, wanted.Timezone);
        return same.Count switch
        {
            1 => Result.Ok(same[0]),
            0 => Result.Fail<Slot>($"Class {code} has no time {ClassChangeLines.Words(words)}"),
            _ => Result.Fail<Slot>(Twice(code, words)),
        };
    }

    private static bool Same(Slot s, ScheduleInput.Slot t) =>
        s.Day == t.Day && s.Hour == t.Hour && s.Minute == t.Minute && s.Timezone.Replace("Calcutta", "Kolkata", StringComparison.Ordinal) == t.Timezone;

    private static string Twice(string code, ClassTime time) => $"Class {code} has more than one time {ClassChangeLines.Words(time)}: change its times on the screen";

    private static JsonElement ToJson(IReadOnlyList<Wanted> week) => Element(new JsonArray([.. week.Select(s =>
    {
        var slot = new JsonObject { ["day"] = s.Day, ["hour"] = s.Hour, ["minute"] = s.Minute, ["timezone"] = s.Timezone };
        if (s.Id is int id)
        {
            slot["id"] = id;
        }

        return (JsonNode?)slot;
    })]));

    private static JsonElement Element(JsonNode? node)
    {
        using var document = JsonDocument.Parse(node?.ToJsonString() ?? "null");
        return document.RootElement.Clone();
    }

    private async Task<List<Slot>> SlotsAsync(int classId) =>
        await tx.ListAsync(
            $"""
            select s.id as "Id", coalesce(s.day, 0) as "Day", coalesce(s.hour, 0) as "Hour", coalesce(s.minute, 0) as "Minute", coalesce(s.timezone::text, '') as "Timezone",
                   exists (select 1 from classes.class_schedule_topics t where t.class_schedule_id = s.id and t.deleted_at is null) as "Topics"
            from classes.class_schedules s
            where s.class_id = {classId} and s.deleted_at is null
            order by s.day, s.hour, s.minute, s.id
            limit {MaxRows}
            """,
            row => new Slot(row.Int("Id"), row.Int("Day"), row.Int("Hour"), row.Int("Minute"), row.Text("Timezone"), row.Bool("Topics")),
            ct);

    private async Task<Result<ChangeLine>> CloseAsync(ClassChangeAsk ask)
    {
        var body = ClassChangeAsks.Body(new JsonObject
        {
            ["type"] = ClassChangeAsks.Raw(ask.Get("type")),
            ["effectiveDate"] = ClassChangeAsks.Raw(ask.Get("date")),
            ["reason"] = ClassChangeAsks.Raw(ask.Get("reason")),
        });
        var input = body.IsSuccess ? ClassWrites.ParseClose(body.Value!) : Result.Fail<DeactivationRules.Input>(body.Error!);
        if (!input.IsSuccess)
        {
            return Result.Fail<ChangeLine>(input.Error!);
        }

        var id = ask.ClassId!.Value;
        if (await ClassWrites.ClosableAsync(tx, id, ct) is { } blocked)
        {
            return Result.Fail<ChangeLine>(blocked.Detail);
        }

        var head = await HeadAsync(id);
        var students = await tx.ScalarAsync<int>(
            $"""select count(*)::int as "Value" from classes.class_students where class_id = {id} and removed_at is null and status = 'A'""", ct) ?? 0;
        var reminders = await tx.ScalarAsync<int>(
            $"""select count(*)::int as "Value" from notifications.v_class_reminders where class_id = {id} and active""", ct) ?? 0;
        return await ClassWrites.CloseAsync(tx, clock, id, input.Value!, by, ct) is null
            ? Result.Fail<ChangeLine>(ClassWrites.NotActive(id, "I").Detail)
            : Result.Ok(ClassChangeLines.Closed(head.Words, head.Teacher, input.Value!, students, reminders));
    }
}
