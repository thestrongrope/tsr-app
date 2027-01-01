using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The checks and writes of the four routes that open, correct and close a class, on the caller's transaction: the routes and the changes asked for through an AI app
/// (<c>ClassChanges</c>) both run them. Nothing is committed here. Opening is this file; the order of each route's checks is said in its slice.
/// </summary>
internal static partial class ClassWrites
{
    private const int MaxText = 300;
    private const int MaxRows = 20000;
    private const int LinkLength = 10;
    private const int LinkTries = 20;
    private const string Base36 = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    private static readonly string[] MenCodes = ["", "SM", "AG", "MK", "AY", "B"];
    private static readonly string[] WomenCodes = ["", "SL", "ABL", "ML", "AL", "BL"];

    internal sealed record ClassCreated(int ClassId, int CreatedBy);

    internal sealed record NewClass(int Gender, int LevelId, string Location, string City, string Country, int Teacher, List<int> Tags, IReadOnlyList<ScheduleInput.Slot> Slots);

    // PHP keys the limit by the lower-cased signature itself; a member-token key is an int, so the signature is hashed to one (a collision only makes two different classes share a minute).
    public static int Signature(NewClass i)
    {
        var text = string.Join('|', i.Gender, i.LevelId, i.Location, i.City, i.Country).ToLowerInvariant();
        return BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0);
    }

    public static async Task<Result<NewClass>> ParseNewAsync(DbTx tx, JsonBody body, int gender, CancellationToken ct)
    {
        if (!PhpValue.IsInt(body.Get("levelId"), out var level) || level <= 0)
        {
            return Result.Fail<NewClass>("levelId is required");
        }

        var texts = new List<string>();
        foreach (var field in new[] { "location", "city", "country" })
        {
            var text = RequiredText(body.Get(field), field);
            if (!text.IsSuccess)
            {
                return Result.Fail<NewClass>(text.Error!);
            }

            texts.Add(text.Value!);
        }

        if (!PhpValue.IsInt(body.Get("teacher"), out var teacher) || teacher <= 0)
        {
            return Result.Fail<NewClass>("teacher is required");
        }

        var token = (int)Math.Min(teacher, int.MaxValue);
        if (!await TeacherSearch.IsCandidateAsync(tx, token, gender == 1, ct))
        {
            return Result.Fail<NewClass>("teacher is not a member who can be assigned");
        }

        var tags = ParseTags(body.Get("tags"));
        if (!tags.IsSuccess)
        {
            return Result.Fail<NewClass>(tags.Error!);
        }

        var topicIds = (await tx.ListAsync(
            $"""select id as "Value" from classes.topics where deleted_at is null limit {MaxRows}""",
            row => row.Int("Value"),
            ct)).ToHashSet();
        var slots = ScheduleInput.Parse(body.Get("schedules"), topicIds);
        if (!slots.IsSuccess)
        {
            return Result.Fail<NewClass>(slots.Error!);
        }

        return slots.Value!.Count == 0
            ? Result.Fail<NewClass>("schedules needs at least one weekly slot")
            : Result.Ok(new NewClass(gender, (int)Math.Min(level, int.MaxValue), texts[0], texts[1], texts[2], token, tags.Value!, slots.Value!));
    }

    private static Result<string> RequiredText(JsonElement value, string field)
    {
        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : null;
        if (text is null || PhpText.Trim(text).Length == 0)
        {
            return Result.Fail<string>($"{field} is required");
        }

        if (PhpText.CodePointCount(text) > MaxText)
        {
            return Result.Fail<string>($"{field} must be at most 300 characters");
        }

        return text.Contains('\0') ? Result.Fail<string>($"{field} must not contain a NUL byte") : Result.Ok(PhpText.Trim(text));
    }

    private static Result<List<int>> ParseTags(JsonElement value)
    {
        var ids = new List<int>();
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return Result.Ok(ids);
        }

        if (value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
        {
            return Result.Fail<List<int>>("tags must be a list of tag ids");
        }

        foreach (var (_, tag) in JsonBody.Entries(value))
        {
            if (!PhpValue.IsInt(tag, out var id))
            {
                return Result.Fail<List<int>>("tags must be a list of tag ids");
            }

            ids.Add((int)Math.Clamp(id, int.MinValue, int.MaxValue));
        }

        return Result.Ok(ids);
    }

    /// <summary>The class, its live tags, its slots and one event. Nothing is committed.</summary>
    public static async Task<(int Id, string Code)> CreateAsync(DbTx tx, TimeProvider clock, NewClass input, int by, CancellationToken ct)
    {
        var count = (await tx.ScalarAsync<int>(
            $"""select count(*)::int as "Value" from classes.classes where class_level_id = {input.LevelId} and gender = {input.Gender}""",
            ct) ?? throw new InvalidOperationException("A count returned no row.")) + 1;
        var levelNames = await tx.ListAsync(
            $"""select name as "Value" from classes.class_levels where id = {input.LevelId} limit 1""",
            row => row.Text("Value"),
            ct);
        var codes = input.Gender == 1 ? MenCodes : WomenCodes;
        var code = input.LevelId < codes.Length ? codes[input.LevelId] + count : count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var name = (levelNames.Count == 0 ? "Unknown" : levelNames[0]) + count;
        var link = await NewLinkAsync(tx, ct);

        var id = await tx.ScalarAsync<int>($"""select nextval(pg_get_serial_sequence('classes.classes', 'id'))::int as "Value" """, ct)
            ?? throw new InvalidOperationException("The classes sequence returned no value.");
        await tx.ExecuteAsync(
            $"""
            insert into classes.classes (id, code, link, name, class_level_id, gender, location, city, country, teacher, created_by)
            values ({id}, {code}, {link}, {name}, {input.LevelId}, {input.Gender}, {input.Location}, {input.City}, {input.Country}, {input.Teacher}, {by})
            """,
            ct);
        await InsertTagsAsync(tx, id, input.Tags, by, ct);
        foreach (var slot in input.Slots)
        {
            await tx.ExecuteAsync(
                $"""
                insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by)
                values ({id}, {slot.Day}, {slot.Hour}, {slot.Minute}, {slot.Timezone}, {by})
                """,
                ct);
        }

        await Outbox.WriteAsync(tx, "classes.class_created", new ClassCreated(id, by), ClassesJson.Default.ClassCreated, clock, ct);
        return (id, code);
    }

    private static async Task InsertTagsAsync(DbTx tx, int classId, List<int> submitted, int by, CancellationToken ct)
    {
        var requested = submitted.ToArray();
        var valid = await tx.ListAsync(
            $"""select id as "Value" from classes.tags where deleted_at is null and id = any({requested}) limit {MaxRows}""",
            row => row.Int("Value"),
            ct);
        foreach (var tag in valid)
        {
            await tx.ExecuteAsync(
                $"""
                insert into classes.class_tags (class_id, tag_id, created_by) values ({classId}, {tag}, {by})
                on conflict (class_id, tag_id) do update set deleted_at = null, deleted_by = null
                """,
                ct);
        }
    }

    // PHP's trigger classes_before_create: ten random base-36 characters, redrawn while another class has them (bounded here).
    private static async Task<string> NewLinkAsync(DbTx tx, CancellationToken ct)
    {
        for (var attempt = 0; attempt < LinkTries; attempt++)
        {
            var link = string.Create(LinkLength, 0, static (span, _) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    span[i] = Base36[RandomNumberGenerator.GetInt32(Base36.Length)];
                }
            });
            if (!await LinkTakenAsync(tx, link, ct))
            {
                return link;
            }
        }

        throw new InvalidOperationException("Could not draw an unused class link.");
    }

    internal static Task<bool> LinkTakenAsync(DbTx tx, string link, CancellationToken ct) =>
        tx.AnyAsync($"""select 1 as "Value" from classes.classes where link = {link}::citext limit 1""", ct);
}
