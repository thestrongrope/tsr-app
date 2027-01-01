using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>Correcting a class: its details and tags, and its weekly slots.</summary>
internal static partial class ClassWrites
{
    /// <summary>PHP's LANGUAGES: what a class can be taught in.</summary>
    public static readonly (int Id, string Name)[] Languages = [(1, "English"), (2, "Urdu"), (3, "Gujarati")];

    private static readonly string[] TextFields = ["address", "city", "country", "location"];

    public static string? LanguageName(int? id) => Languages.FirstOrDefault(l => l.Id == id).Name;

    internal sealed record ClassUpdated(int ClassId, int ChangedBy);

    internal sealed record ScheduleReplaced(int ClassId, int SlotCount, int ChangedBy);

    internal sealed record ClassEdit(
        int? LanguageId,
        string? StartedOn,
        string Format,
        Dictionary<string, string?> Text,
        int Teacher,
        List<int> Tags,
        IReadOnlyList<ScheduleInput.Slot> Slots);

    // [0-9], not \d: .NET's \d also matches other scripts' digits, which int.Parse then refuses.
    [GeneratedRegex(@"^([0-9]{4})-([0-9]{2})-([0-9]{2})$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex DateShape();

    public static async Task<Result<ClassEdit>> ParseUpdateAsync(DbTx tx, JsonBody body, ClassGuards.ClassHead head, CancellationToken ct)
    {
        if (!TryLanguage(body.Get("languageId"), out var language))
        {
            return Result.Fail<ClassEdit>("languageId is not a known language");
        }

        var started = body.Get("startedOn");
        if (!IsNull(started) && !IsRealDate(started))
        {
            return Result.Fail<ClassEdit>("startedOn must be a date as YYYY-MM-DD");
        }

        var format = body.Get("format");
        if (format.ValueKind != JsonValueKind.String || format.GetString() is not ("Online" or "Offline"))
        {
            return Result.Fail<ClassEdit>("format must be Online or Offline");
        }

        var text = new Dictionary<string, string?>();
        foreach (var field in TextFields)
        {
            var parsed = OptionalText(body.Get(field), field);
            if (!parsed.IsSuccess)
            {
                return Result.Fail<ClassEdit>(parsed.Error!);
            }

            text[field] = parsed.Value;
        }

        var teacher = await TeacherAsync(tx, body.Get("teacher"), head, ct);
        if (!teacher.IsSuccess)
        {
            return Result.Fail<ClassEdit>(teacher.Error!);
        }

        var tags = ParseTags(body.Get("tags"));
        if (!tags.IsSuccess)
        {
            return Result.Fail<ClassEdit>(tags.Error!);
        }

        var topicIds = (await tx.ListAsync(
            $"""select id as "Value" from classes.topics where deleted_at is null limit {MaxRows}""",
            row => row.Int("Value"),
            ct)).ToHashSet();
        var slots = ScheduleInput.Parse(body.Get("schedules"), topicIds);
        if (!slots.IsSuccess)
        {
            return Result.Fail<ClassEdit>(slots.Error!);
        }

        return Result.Ok(new ClassEdit(language, IsNull(started) ? null : started.GetString(), format.GetString()!, text, teacher.Value, tags.Value!, slots.Value!));
    }

    internal sealed record Optional(string? StartedOn, int? LanguageId, string Format, string? Address);

    /// <summary>What opening a class may give besides the route's fields, checked as a correction checks it; one not given is the column's default.</summary>
    public static Result<Optional> ParseOptional(JsonBody body)
    {
        if (!TryLanguage(body.Get("languageId"), out var language))
        {
            return Result.Fail<Optional>("languageId is not a known language");
        }

        var started = body.Get("startedOn");
        if (!IsNull(started) && !IsRealDate(started))
        {
            return Result.Fail<Optional>("startedOn must be a date as YYYY-MM-DD");
        }

        var format = IsNull(body.Get("format")) ? "Offline" : body.Get("format").ToString();
        if (format is not ("Online" or "Offline"))
        {
            return Result.Fail<Optional>("format must be Online or Offline");
        }

        var address = OptionalText(body.Get("address"), "address");
        return address.IsSuccess
            ? Result.Ok(new Optional(IsNull(started) ? null : started.GetString(), language, format, address.Value))
            : Result.Fail<Optional>(address.Error!);
    }

    public static Task<int> SaveOptionalAsync(DbTx tx, int classId, Optional o, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"update classes.classes set started_on = {o.StartedOn}::date, language_id = {o.LanguageId}, format = {o.Format}, address = {o.Address} where id = {classId}", ct);

    private static bool IsNull(JsonElement value) => value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;

    // PHP: isset(LANGUAGES[$value]) with array-key rules: an int, a whole float, true, or text that is a canonical integer, naming 1 to 3.
    private static bool TryLanguage(JsonElement value, out int? language)
    {
        language = null;
        if (IsNull(value))
        {
            return true;
        }

        long id;
        switch (value.ValueKind)
        {
            case JsonValueKind.True:
                id = 1;
                break;
            case JsonValueKind.Number when value.TryGetDouble(out var number) && number == Math.Floor(number):
                id = (long)number;
                break;
            case JsonValueKind.String when Regex.IsMatch(value.GetString() ?? string.Empty, @"^(0|[1-9][0-9]{0,9})$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)):
                id = long.Parse(value.GetString()!, CultureInfo.InvariantCulture);
                break;
            default:
                return false;
        }

        if (id is < 1 or > 3)
        {
            return false;
        }

        language = (int)id;
        return true;
    }

    // DateTime::createFromFormat('Y-m-d') whose format() equals the input: four digits, two, two, a real day.
    private static bool IsRealDate(JsonElement value)
    {
        var match = value.ValueKind == JsonValueKind.String ? DateShape().Match(value.GetString()!) : null;
        if (match is not { Success: true })
        {
            return false;
        }

        var year = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var month = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        return year >= 1 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month);
    }

    private static Result<string?> OptionalText(JsonElement value, string field)
    {
        if (IsNull(value))
        {
            return Result.Ok<string?>(null);
        }

        var text = value.ValueKind == JsonValueKind.String ? value.GetString()! : null;
        if (text is null || PhpText.CodePointCount(text) > MaxText)
        {
            return Result.Fail<string?>($"{field} must be at most 300 characters");
        }

        if (text.Contains('\0'))
        {
            return Result.Fail<string?>($"{field} must not contain a NUL byte");
        }

        var trimmed = PhpText.Trim(text);
        return Result.Ok<string?>(trimmed.Length == 0 ? null : trimmed);
    }

    private static async Task<Result<int>> TeacherAsync(DbTx tx, JsonElement value, ClassGuards.ClassHead head, CancellationToken ct)
    {
        if (!PhpValue.IsInt(value, out var number) || number <= 0)
        {
            return Result.Fail<int>("teacher is required");
        }

        var teacher = (int)Math.Min(number, int.MaxValue);
        var current = (await tx.ListAsync(
            $"""select coalesce(teacher, 0) as "Value" from classes.classes where id = {head.Id}""",
            row => row.Int("Value"),
            ct)).Single();
        if (teacher != current && !await TeacherSearch.IsCandidateAsync(tx, teacher, head.Gender == 1, ct))
        {
            return Result.Fail<int>("teacher is not a member who can be assigned");
        }

        return Result.Ok(teacher);
    }

    /// <summary>The route's whole write: the details, the tags, the weekly slots with their topics and one event. Nothing is committed.</summary>
    public static async Task UpdateAsync(DbTx tx, TimeProvider clock, int classId, ClassEdit edit, int by, CancellationToken ct)
    {
        await SaveDetailsAsync(tx, classId, edit, by, ct);
        await ScheduleWriter.ApplyAsync(tx, classId, edit.Slots, by, ct);
        await WriteUpdatedAsync(tx, clock, classId, by, ct);
    }

    /// <summary>The class's own columns and its tags, without the slots.</summary>
    public static async Task SaveDetailsAsync(DbTx tx, int classId, ClassEdit c, int by, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"""
            update classes.classes set started_on = {c.StartedOn}::date, language_id = {c.LanguageId}, location = {c.Text["location"]}, format = {c.Format}, address = {c.Text["address"]},
                   city = {c.Text["city"]}, country = {c.Text["country"]}, teacher = {c.Teacher}, updated_by = {by}
            where id = {classId}
            """,
            ct);
        await SaveTagsAsync(tx, classId, c.Tags, by, ct);
    }

    public static Task WriteUpdatedAsync(DbTx tx, TimeProvider clock, int classId, int by, CancellationToken ct) =>
        Outbox.WriteAsync(tx, "classes.class_updated", new ClassUpdated(classId, by), ClassesJson.Default.ClassUpdated, clock, ct);

    /// <summary>
    /// The weekly slots replaced, topics of kept slots left alone, and one event. Nothing is committed. The class's row is locked first: the screen's save and a change through an AI app
    /// (which locks it before it reads the week) take turns, and neither writes over what it has not read.
    /// </summary>
    public static async Task ReplaceScheduleAsync(DbTx tx, TimeProvider clock, int classId, IReadOnlyList<ScheduleInput.Slot> slots, int by, CancellationToken ct)
    {
        await tx.ListAsync($"""select id as "Id" from classes.classes where id = {classId} for update""", row => row.Int("Id"), ct);
        await ScheduleWriter.ReplaceAsync(tx, classId, slots, by, ct);
        await Outbox.WriteAsync(tx, "classes.schedule_replaced", new ScheduleReplaced(classId, slots.Count, by), ClassesJson.Default.ScheduleReplaced, clock, ct);
    }

    // PHP: the submitted ids that are live tags; added ones are (re)activated, ids the class had and no longer lists are soft-deleted.
    private static async Task SaveTagsAsync(DbTx tx, int classId, List<int> submitted, int by, CancellationToken ct)
    {
        var requested = submitted.ToArray();
        var valid = (await tx.ListAsync(
            $"""select id as "Value" from classes.tags where deleted_at is null and id = any({requested}) limit {MaxRows}""",
            row => row.Int("Value"),
            ct)).ToHashSet();
        var current = (await tx.ListAsync(
            $"""
            select t.id as "Value" from classes.class_tags ct join classes.tags t on t.id = ct.tag_id
            where ct.class_id = {classId} and t.deleted_at is null and ct.deleted_at is null limit {MaxRows}
            """,
            row => row.Int("Value"),
            ct)).ToHashSet();

        foreach (var tag in valid.Except(current))
        {
            await tx.ExecuteAsync(
                $"""
                insert into classes.class_tags (class_id, tag_id, created_by) values ({classId}, {tag}, {by})
                on conflict (class_id, tag_id) do update set deleted_at = null, deleted_by = null
                """,
                ct);
        }

        foreach (var tag in current.Except(valid))
        {
            await tx.ExecuteAsync(
                $"update classes.class_tags set deleted_at = now(), deleted_by = {by} where class_id = {classId} and tag_id = {tag} and deleted_at is null",
                ct);
        }
    }
}
