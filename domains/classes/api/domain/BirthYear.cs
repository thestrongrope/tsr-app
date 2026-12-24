using System.Globalization;
using System.Text.Json;

namespace Tsr.Classes.Api.Domain;

/// <summary>An extra student's year of birth (issue 410), as the edit body and a pasted bulk line give it. The current year comes from the caller's clock.</summary>
internal static class BirthYear
{
    private const int Earliest = 1900;

    /// <summary>What an edit body says: nothing (<see cref="Present"/> false, keep the stored year), or a year to store, null to clear it.</summary>
    internal readonly record struct Sent(bool Present, int? Year);

    /// <summary>The body's <c>birthYear</c>: absent, null, "" or a whole number from 1900 to <paramref name="currentYear"/>. False for anything else, a year in text included.</summary>
    public static bool TryRead(JsonElement value, int currentYear, out Sent sent)
    {
        sent = new Sent(value.ValueKind != JsonValueKind.Undefined, null);
        if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return true;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString()!.Length == 0;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var year) || !IsInRange(year, currentYear))
        {
            return false;
        }

        sent = new Sent(true, year);
        return true;
    }

    /// <summary>A year written as four digits (the third item of a bulk line).</summary>
    public static bool TryParse(string text, int currentYear, out int year)
    {
        year = 0;
        return text.Length == 4 && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out year) && IsInRange(year, currentYear);
    }

    public static string Refusal(int currentYear) => string.Create(CultureInfo.InvariantCulture, $"The year of birth must be a whole year from {Earliest} to {currentYear}");

    private static bool IsInRange(int year, int currentYear) => year >= Earliest && year <= currentYear;
}
