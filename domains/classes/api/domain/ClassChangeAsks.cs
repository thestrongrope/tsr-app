using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>One change of a class as it was asked: its action, the class (none when opening one) and its values.</summary>
internal sealed record ClassChangeAsk(string Action, int? ClassId, JsonElement Values)
{
    public bool Has(string name) => Values.TryGetProperty(name, out _);

    public JsonElement Get(string name) => Values.TryGetProperty(name, out var value) ? value : default;
}

/// <summary>
/// The values an AI app gives, by name, and the route's body made of them: the routes' readers then check them and refuse in the screens' words.
/// A value that has no form in the body is passed as it was sent, for the reader to refuse.
/// </summary>
internal static partial class ClassChangeAsks
{
    public const string Open = "open_class";
    public const string Change = "change_class";
    public const string AddTime = "add_class_time";
    public const string MoveTime = "move_class_time";
    public const string RemoveTime = "remove_class_time";
    public const string SetWeek = "set_class_week";
    public const string Close = "close_class";

    private static readonly Dictionary<string, string[]> Taken = new(StringComparer.Ordinal)
    {
        [Open] = ["gender", "level", "location", "city", "country", "teacher", "times", "start_date", "language", "format", "address", "tags"],
        [Change] = ["class_id", "teacher", "start_date", "language", "format", "location", "address", "city", "country", "tags"],
        [AddTime] = ["class_id", "time"],
        [MoveTime] = ["class_id", "from", "to"],
        [RemoveTime] = ["class_id", "time"],
        [SetWeek] = ["class_id", "times"],
        [Close] = ["class_id", "type", "date", "reason"],
    };

    private static readonly string[] Days = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    public static IReadOnlyList<string> Actions { get; } = [.. Taken.Keys];

    [GeneratedRegex("^([0-9]{1,2}):([0-9]{2})$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Clock();

    public static Result<ClassChangeAsk> Read(string action, JsonElement values)
    {
        if (values.ValueKind != JsonValueKind.Object)
        {
            return Result.Fail<ClassChangeAsk>("Each change must be an object");
        }

        if (values.EnumerateObject().Select(p => p.Name).FirstOrDefault(p => !Taken[action].Contains(p, StringComparer.Ordinal)) is { } unknown)
        {
            return Result.Fail<ClassChangeAsk>("Unknown field: " + Short(unknown));
        }

        if (action == Open)
        {
            return Result.Ok(new ClassChangeAsk(action, null, values));
        }

        return values.TryGetProperty("class_id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var number) && number > 0
            ? Result.Ok(new ClassChangeAsk(action, number, values))
            : Result.Fail<ClassChangeAsk>("class_id must be the number find_classes gives");
    }

    /// <summary>A name as the id it has in <paramref name="known"/>; not given or null stays so, and anything but a name, a number too, is refused with the names there are.</summary>
    public static Result<JsonNode?> IdOfName(JsonElement value, IReadOnlyList<(int Id, string Name)> known, string what)
    {
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Result.Ok<JsonNode?>(null);
        }

        var name = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        var found = value.ValueKind == JsonValueKind.String ? known.FirstOrDefault(k => string.Equals(k.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) : default;
        return found.Name is null
            ? Result.Fail<JsonNode?>($"Unknown {what}: {Short(name)}. There are: {string.Join(", ", known.Select(k => k.Name))}")
            : Result.Ok<JsonNode?>(JsonValue.Create(found.Id));
    }

    /// <summary>A list of tag names as their ids; null is no tags.</summary>
    public static Result<JsonNode?> TagIds(JsonElement value, IReadOnlyList<(int Id, string Name)> known)
    {
        if (value.ValueKind != JsonValueKind.Array)
        {
            return Result.Ok(value.ValueKind == JsonValueKind.Null ? new JsonArray() : Raw(value));
        }

        var ids = new JsonArray();
        foreach (var item in value.EnumerateArray())
        {
            var id = IdOfName(item, known, "tag");
            if (!id.IsSuccess)
            {
                return id;
            }

            ids.Add(id.Value);
        }

        return Result.Ok<JsonNode?>(ids);
    }

    public static JsonNode? FormatOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is "online" or "offline"
            ? JsonValue.Create(value.GetString() == "online" ? "Online" : "Offline")
            : Raw(value);

    /// <summary>A time {day, time, timezone} as the route's slot; a part that cannot be read is left out, which the reader refuses.</summary>
    public static Result<JsonNode?> SlotOf(JsonElement time)
    {
        if (time.ValueKind != JsonValueKind.Object)
        {
            return Result.Ok(Raw(time));
        }

        var slot = new JsonObject();
        if (time.TryGetProperty("day", out var day) && day.ValueKind != JsonValueKind.Null)
        {
            var named = day.ValueKind == JsonValueKind.String ? day.GetString()! : day.GetRawText();
            var at = day.ValueKind == JsonValueKind.String ? Array.IndexOf(Days, named.Trim().ToLowerInvariant()) : -1;
            if (at < 0)
            {
                return Result.Fail<JsonNode?>($"Unknown weekday: {Short(named)}. There are: {string.Join(", ", Days)}");
            }

            slot["day"] = JsonValue.Create(at + 1);
        }

        var clock = time.TryGetProperty("time", out var text) && text.ValueKind == JsonValueKind.String ? Clock().Match(text.GetString()!) : null;
        if (clock is { Success: true })
        {
            slot["hour"] = JsonValue.Create(int.Parse(clock.Groups[1].Value, CultureInfo.InvariantCulture));
            slot["minute"] = JsonValue.Create(int.Parse(clock.Groups[2].Value, CultureInfo.InvariantCulture));
        }

        if (time.TryGetProperty("timezone", out var zone))
        {
            if (zone.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
            {
                return Result.Fail<JsonNode?>(WithZones(ScheduleInput.UnknownZone));
            }

            slot["timezone"] = Raw(zone);
        }

        return Result.Ok<JsonNode?>(slot);
    }

    public static Result<JsonNode?> SlotsOf(JsonElement times)
    {
        if (times.ValueKind != JsonValueKind.Array)
        {
            return Result.Ok(Raw(times));
        }

        var slots = new JsonArray();
        foreach (var time in times.EnumerateArray())
        {
            var slot = SlotOf(time);
            if (!slot.IsSuccess)
            {
                return slot;
            }

            slots.Add(slot.Value);
        }

        return Result.Ok<JsonNode?>(slots);
    }

    /// <summary>The reader's refusal of a timezone with those there are.</summary>
    public static string WithZones(string refusal) => refusal == ScheduleInput.UnknownZone
        ? $"{refusal}. There are: {string.Join(", ", Timezones.All.Select(t => (string?)t["timezone"]))}"
        : refusal;

    public static JsonNode? Raw(JsonElement value) => value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : JsonNode.Parse(value.GetRawText());

    public static Result<JsonBody> Body(JsonObject fields) => JsonBody.Parse(Encoding.UTF8.GetBytes(fields.ToJsonString()));

    private static string Short(string value) => value.Length <= 100 ? value : value[..100];
}
