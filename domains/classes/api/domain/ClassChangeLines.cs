using System.Globalization;

namespace Tsr.Classes.Api.Domain;

/// <summary>The words of the changes of classes asked for through an AI app.</summary>
internal static class ClassChangeLines
{
    /// <summary>A slot as a change takes it; <paramref name="day"/> is 1 (Monday) to 7.</summary>
    public static ClassTime TimeOf(int day, int hour, int minute, string? timezone) => new(
        ((DayOfWeek)(day % 7)).ToString().ToLowerInvariant(), string.Create(CultureInfo.InvariantCulture, $"{hour:00}:{minute:00}"), timezone ?? string.Empty);
}
