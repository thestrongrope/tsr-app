using System.Globalization;
using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>A field of a change: whether it was sent, and what it says (null clears it).</summary>
internal readonly record struct Sent<T>(bool Given, T Value);

/// <summary>The fields of a meeting as sent to schedule or change it.</summary>
internal sealed record MeetingFields(
    DateOnly? Date, TimeOnly? Time, string? Timezone, int? Length, Sent<string?> Place, Sent<string?> Link, Sent<string?> Agenda, Sent<int?> LedBy)
{
    public bool Nothing => Date is null && Time is null && Timezone is null && Length is null && !Place.Given && !Link.Given && !Agenda.Given && !LedBy.Given;
}

/// <summary>The fields the meeting routes send, each refused with 422 and a plain sentence.</summary>
internal static class MeetingInput
{
    public const string BadLeader = "Choose somebody invited to this meeting to lead it.";
    private const string BadDate = "date must be a date, YYYY-MM-DD, from 2000 to a year from today.";
    private const string BadTime = "time must be a time, HH:mm.";
    private const string BadZone = "Choose a time zone.";
    private const string BadLength = "The length must be 5 to 720 minutes.";
    private const string BadPlace = "The place must be at most 200 characters.";
    private const string BadLink = "The link must be a web address of at most 500 characters.";
    private const string BadAgenda = "The agenda must be at most 4000 characters.";
    private const string BadRepeat = "The repeat must be weekly, fortnightly or monthly.";
    private const string BadUntil = "A repeat ends on a date from its first date to a year after it.";
    private const int MinLength = 5;
    private const int MaxLength = 720;

    private static readonly DateOnly Earliest = new(2000, 1, 1);

    /// <summary>With <paramref name="all"/>, the date, time, zone and length must be there (a new meeting); without it an absent field is unchanged.</summary>
    public static Outcome<MeetingFields> Fields(JsonBody body, DateOnly today, bool all)
    {
        var when = When(body, today, all);
        if (when.Failed)
        {
            return Outcome<MeetingFields>.Fail(when.Refusal!);
        }

        var place = Text(body, "place", 200, BadPlace);
        var link = Link(body);
        var agenda = Text(body, "agenda", 4000, BadAgenda);
        var leader = Leader(body);
        var refusal = place.Refusal ?? link.Refusal ?? agenda.Refusal ?? leader.Refusal;
        return refusal is not null
            ? Outcome<MeetingFields>.Fail(refusal)
            : Outcome<MeetingFields>.Ok(when.Value! with { Place = place.Value, Link = link.Value, Agenda = agenda.Value, LedBy = leader.Value });
    }

    /// <summary>The dates of a new meeting: its own alone without a repeat; else up to the end date, at most a year after the first and from today.</summary>
    public static Outcome<IReadOnlyList<DateOnly>> Dates(JsonBody body, DateOnly first, DateOnly today)
    {
        var repeat = body.Get("repeat");
        if (repeat.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Outcome<IReadOnlyList<DateOnly>>.Ok([first]);
        }

        var every = StringOf(repeat, "every");
        if (every is null || !Repeats.IsEvery(every))
        {
            return Invalid<IReadOnlyList<DateOnly>>(BadRepeat);
        }

        return DateOf(StringOf(repeat, "until")) is DateOnly until && until >= first && until <= first.AddYears(1) && until <= today.AddYears(1)
            ? Outcome<IReadOnlyList<DateOnly>>.Ok(Repeats.Dates(first, every, until))
            : Invalid<IReadOnlyList<DateOnly>>(BadUntil);
    }

    /// <summary>A text that may be left out: trimmed, empty is null, at most <paramref name="max"/> code points, no NUL.</summary>
    public static Outcome<Sent<string?>> Text(JsonBody body, string field, int max, string message)
    {
        var value = body.Get(field);
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Outcome<Sent<string?>>.Ok(new(value.ValueKind == JsonValueKind.Null, null));
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return Invalid<Sent<string?>>(message);
        }

        var text = PhpText.Trim(value.GetString()!);
        return PhpText.CodePointCount(text) <= max && !text.Contains('\0', StringComparison.Ordinal)
            ? Outcome<Sent<string?>>.Ok(new(true, text.Length == 0 ? null : text))
            : Invalid<Sent<string?>>(message);
    }

    public static DateOnly? DateOf(string? text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static Outcome<T> Invalid<T>(string detail) => Outcome<T>.Fail(422, detail);

    private static Outcome<MeetingFields> When(JsonBody body, DateOnly today, bool all)
    {
        var date = Read(body, "date", all, v => v.ValueKind == JsonValueKind.String && DateOf(v.GetString()) is DateOnly d && d >= Earliest && d <= today.AddYears(1) ? d : (DateOnly?)null);
        var time = Read(body, "time", all, v => v.ValueKind == JsonValueKind.String && TimeOnly.TryParseExact(v.GetString(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : (TimeOnly?)null);
        var zone = Read(body, "timezone", all, v => v.ValueKind == JsonValueKind.String && WallClock.Zone(v.GetString()) is not null ? (Zone?)new Zone(PhpText.Trim(v.GetString()!)) : null);
        var length = Read(body, "length_minutes", all, v => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n is >= MinLength and <= MaxLength ? n : (int?)null);
        var bad = (date.Bad, time.Bad, zone.Bad, length.Bad) switch
        {
            (true, _, _, _) => BadDate,
            (_, true, _, _) => BadTime,
            (_, _, true, _) => BadZone,
            (_, _, _, true) => BadLength,
            _ => null,
        };
        return bad is null
            ? Outcome<MeetingFields>.Ok(new MeetingFields(date.Value, time.Value, zone.Value?.Name, length.Value, default, default, default, default))
            : Invalid<MeetingFields>(bad);
    }

    // Bad: sent and not readable, or missing where it must be there.
    private static (bool Bad, T? Value) Read<T>(JsonBody body, string field, bool required, Func<JsonElement, T?> parse)
        where T : struct
    {
        if (!body.Has(field))
        {
            return (required, null);
        }

        var value = parse(body.Get(field));
        return (value is null, value);
    }

    private static Outcome<Sent<string?>> Link(JsonBody body)
    {
        var text = Text(body, "link", 500, BadLink);
        if (text.Failed || text.Value.Value is not { } link)
        {
            return text;
        }

        var web = Uri.TryCreate(link, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) && !link.Any(char.IsWhiteSpace);
        return web ? text : Invalid<Sent<string?>>(BadLink);
    }

    private static Outcome<Sent<int?>> Leader(JsonBody body)
    {
        var value = body.Get("led_by_number");
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return Outcome<Sent<int?>>.Ok(new(value.ValueKind == JsonValueKind.Null, null));
        }

        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number > 0
            ? Outcome<Sent<int?>>.Ok(new(true, number))
            : Invalid<Sent<int?>>(BadLeader);
    }

    private static string? StringOf(JsonElement container, string field) =>
        container.ValueKind == JsonValueKind.Object && container.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private readonly record struct Zone(string Name);
}
