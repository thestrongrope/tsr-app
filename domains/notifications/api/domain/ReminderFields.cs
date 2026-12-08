using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Domain;

/// <summary>One field of an edit: whether the admin gave it (a key that is present counts, even null) and its cleaned value.</summary>
internal readonly record struct Change<T>(bool Set, T? Value);

/// <summary>The cleaned edit of a reminder. A field that was not given is <c>Set = false</c> and is left as it is.</summary>
internal sealed record ReminderEdit(
    Change<string?> Gender, Change<string?> City, Change<string?> Country, Change<string?> Levels, Change<string?> Lang,
    Change<short> LeewayDays, Change<string?> Timezone, Change<short?> Weekday, Change<TimeOnly?> SendTime, Change<short> ScheduleOn, Change<short> Enabled)
{
    public bool Any => Gender.Set || City.Set || Country.Set || Levels.Set || Lang.Set || LeewayDays.Set || Timezone.Set || Weekday.Set || SendTime.Set || ScheduleOn.Set || Enabled.Set;
}

/// <summary>
/// What an admin may set on a reminder, checked before it is saved: Node <c>notifier/reminder-fields.js</c> <c>validateReminderFields</c>, in its order, with its texts. The names are the notifier's (snake_case).
/// Only the fields given are checked, but the result must leave the reminder coherent (a city or a country; a schedule needs a weekday and a send time), judged on the reminder as it is plus the edit.
/// Numbers are read as JavaScript's <c>Number()</c> reads them (null, "" and false are 0, true is 1, "0x10" is 16); an array or an object is refused (JavaScript would read a one-element array as its element).
/// Deviations: the timezone must be one this server can read (<see cref="WallClock.Zone"/>, case sensitive), because the worker has to read it; city, country, levels and timezone longer than their columns are refused with a text (Node's insert failed with a 500).
/// </summary>
internal static partial class ReminderFields
{
    private const string ZoneText = "timezone must be an IANA zone such as Asia/Kolkata or America/Chicago";
    private static readonly string[] Genders = ["gents", "ladies"];
    private static readonly string[] Languages = ["hinglish", "english", "gujarati", "swahili"];

    [GeneratedRegex(@"^([0-9]{1,2}):([0-9]{2})(?::[0-9]{2})?$")]
    private static partial Regex Clock();

    public static Result<ReminderEdit> Check(IReadOnlyDictionary<string, JsonElement> given, ReminderRow current)
    {
        ArgumentNullException.ThrowIfNull(given);
        ArgumentNullException.ThrowIfNull(current);
        var edit = Empty();
        foreach (var step in Steps)
        {
            var (next, problem) = step(given, edit);
            if (problem is not null)
            {
                return Result.Fail<ReminderEdit>(problem);
            }

            edit = next;
        }

        var problemOfWhole = Coherence(edit, current);
        return problemOfWhole is null ? Result.Ok(edit) : Result.Fail<ReminderEdit>(problemOfWhole);
    }

    private static readonly Func<IReadOnlyDictionary<string, JsonElement>, ReminderEdit, (ReminderEdit, string?)>[] Steps =
    [
        (g, e) => OneOf(g, "gender", Genders, v => e with { Gender = v }, e),
        (g, e) => OneOf(g, "lang", Languages, v => e with { Lang = v }, e),
        Levels,
        Place,
        Leeway,
        Zone,
        Switches,
        Weekday,
        SendTime,
    ];

    private static ReminderEdit Empty() => new(default, default, default, default, default, default, default, default, default, default, default);

    private static (ReminderEdit, string?) OneOf(IReadOnlyDictionary<string, JsonElement> g, string name, string[] allowed, Func<Change<string?>, ReminderEdit> set, ReminderEdit edit)
    {
        if (!g.TryGetValue(name, out var value))
        {
            return (edit, null);
        }

        return value.ValueKind == JsonValueKind.String && allowed.Contains(value.GetString()!)
            ? (set(new Change<string?>(true, value.GetString())), null)
            : (edit, $"{name} must be one of {string.Join(", ", allowed)}");
    }

    private static (ReminderEdit, string?) Levels(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (!g.TryGetValue("levels", out var value))
        {
            return (e, null);
        }

        var levels = AsText(value);
        if (levels is null)
        {
            return (e, "levels cannot be empty");
        }

        return levels.Length > 255 ? (e, "levels must be 255 characters or fewer") : (e with { Levels = new Change<string?>(true, levels) }, null);
    }

    private static (ReminderEdit, string?) Place(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (g.TryGetValue("city", out var city))
        {
            var text = AsText(city);
            if (text?.Length > 100)
            {
                return (e, "city must be 100 characters or fewer");
            }

            e = e with { City = new Change<string?>(true, text) };
        }

        if (g.TryGetValue("country", out var country))
        {
            var text = AsText(country);
            if (text?.Length > 100)
            {
                return (e, "country must be 100 characters or fewer");
            }

            e = e with { Country = new Change<string?>(true, text) };
        }

        return (e, null);
    }

    private static (ReminderEdit, string?) Leeway(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (!g.TryGetValue("leeway_days", out var value))
        {
            return (e, null);
        }

        var n = Number(value);
        return n is >= 0 and <= 60 && n == Math.Floor(n)
            ? (e with { LeewayDays = new Change<short>(true, (short)n) }, null)
            : (e, "leeway_days must be a whole number from 0 to 60");
    }

    private static (ReminderEdit, string?) Zone(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (!g.TryGetValue("timezone", out var value))
        {
            return (e, null);
        }

        var zone = AsText(value);
        return zone is not null && WallClock.Zone(zone) is not null
            ? (e with { Timezone = new Change<string?>(true, zone) }, null)
            : (e, ZoneText);
    }

    private static (ReminderEdit, string?) Switches(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (g.TryGetValue("enabled", out var enabled))
        {
            if (AsSwitch(enabled) is not { } on)
            {
                return (e, "enabled must be 0 or 1");
            }

            e = e with { Enabled = new Change<short>(true, on) };
        }

        if (g.TryGetValue("schedule_on", out var schedule))
        {
            if (AsSwitch(schedule) is not { } on)
            {
                return (e, "schedule_on must be 0 or 1");
            }

            e = e with { ScheduleOn = new Change<short>(true, on) };
        }

        return (e, null);
    }

    private static (ReminderEdit, string?) Weekday(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (!g.TryGetValue("weekday", out var value))
        {
            return (e, null);
        }

        if (value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.String && value.GetString()!.Length == 0))
        {
            return (e with { Weekday = new Change<short?>(true, null) }, null);
        }

        var n = Number(value);
        return n is >= 1 and <= 7 && n == Math.Floor(n)
            ? (e with { Weekday = new Change<short?>(true, (short)n) }, null)
            : (e, "weekday must be 1 (Monday) to 7 (Sunday), or empty");
    }

    private static (ReminderEdit, string?) SendTime(IReadOnlyDictionary<string, JsonElement> g, ReminderEdit e)
    {
        if (!g.TryGetValue("send_time", out var value))
        {
            return (e, null);
        }

        var text = AsText(value);
        if (text is null)
        {
            return (e with { SendTime = new Change<TimeOnly?>(true, null) }, null);
        }

        var m = Clock().Match(text);
        var hour = m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 99;
        var minute = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 99;
        return hour <= 23 && minute <= 59
            ? (e with { SendTime = new Change<TimeOnly?>(true, new TimeOnly(hour, minute)) }, null)
            : (e, "send_time must be a time such as 13:00");
    }

    private static string? Coherence(ReminderEdit edit, ReminderRow current)
    {
        var city = edit.City.Set ? edit.City.Value : current.City;
        var country = edit.Country.Set ? edit.Country.Value : current.Country;
        if (string.IsNullOrEmpty(city) && string.IsNullOrEmpty(country))
        {
            return "a reminder needs a city or a country";
        }

        var scheduled = edit.ScheduleOn.Set ? edit.ScheduleOn.Value == 1 : current.ScheduleOn;
        var weekday = edit.Weekday.Set ? edit.Weekday.Value : current.Weekday;
        var sendTime = edit.SendTime.Set ? edit.SendTime.Value : current.SendTime;
        return scheduled && (weekday is null || sendTime is null) ? "a reminder cannot be scheduled without a weekday and a send time" : null;
    }

    /// <summary>JavaScript's <c>String(v).trim()</c>, with an empty result and null as null.</summary>
    private static string? AsText(JsonElement v)
    {
        if (v.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var text = JsString(v).Trim();
        return text.Length == 0 ? null : text;
    }

    private static string JsString(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString()!,
        JsonValueKind.Number => v.GetDouble().ToString("R", CultureInfo.InvariantCulture),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Array => string.Join(',', v.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Null ? string.Empty : JsString(item))),
        JsonValueKind.Object => "[object Object]",
        _ => string.Empty,
    };

    /// <summary>asSwitch: 1, true and "1" are 1; 0, false and "0" are 0; anything else is not a switch.</summary>
    private static short? AsSwitch(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => 1,
        JsonValueKind.False => 0,
        JsonValueKind.Number when v.GetDouble() == 1 => 1,
        JsonValueKind.Number when v.GetDouble() == 0 => 0,
        JsonValueKind.String when v.GetString() == "1" => 1,
        JsonValueKind.String when v.GetString() == "0" => 0,
        _ => null,
    };

    /// <summary>JavaScript's <c>Number(v)</c>; NaN when it is not a number.</summary>
    private static double Number(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.Null or JsonValueKind.False => 0,
        JsonValueKind.True => 1,
        JsonValueKind.String => NumberOfText(v.GetString()!),
        _ => double.NaN,
    };

    private static double NumberOfText(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0)
        {
            return 0;
        }

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return long.TryParse(text[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex) ? hex : double.NaN;
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && !text.Contains("Infinity", StringComparison.Ordinal) ? number : double.NaN;
    }
}
