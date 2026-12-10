using System.Globalization;
using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Domain;

internal sealed record WhatsAppReminder(
    long Id, string Name, string Type, string Gender, string? City, string? Country, string Levels, string Lang,
    long LeewayDays, string Timezone, long? Weekday, string? SendTime, bool ScheduleOn, bool Enabled, string? UpdatedAt);

internal sealed record WhatsAppRun(
    long Id, long? ReminderId, string? FromDate, string? ToDate, string Status, long Sent, long Skipped, long Failed,
    bool DryRun, string? Error, string? StartedAt, string? FinishedAt);

internal sealed record WhatsAppMessage(string Mobile, string? Name, long? Missing, string? Excerpt, string Status, string? Error, string? SentAt);

/// <summary>A <c>notifier_runs</c> row as the admin routes read it. <c>From</c> and <c>To</c> are the dates as <c>yyyy-MM-dd</c> text.</summary>
internal sealed record RunRow(
    long Id, int? ReminderId, string? From, string? To, string Status, int Sent, int Skipped, int Failed, bool DryRun, string? Error, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt);

/// <summary>A <c>notifier_sent_messages</c> row as the admin routes read it.</summary>
internal sealed record MessageRow(string Mobile, string? Name, int? Missing, string? Excerpt, string Status, string? Error, DateTimeOffset SentAt);

/// <summary>
/// What a row of this side's tables becomes on the wire (PHP's api_whatsapp_reminder, api_whatsapp_run and api_whatsapp_message, routes/whatsapp_reminders.php, as they shaped the old notifier's answer).
/// A time is UTC text with its Z (<c>2026-12-01T10:05:30Z</c>); a missing one is null. A run that is <c>queued</c> is shown as <c>running</c>: the app polls only while a run is running, and builds already in store know no other word.
/// Also the small readers of the gateway's JSON answers that the link routes use.
/// </summary>
internal static class NotifierRows
{
    public static WhatsAppReminder Wire(ReminderRow r) => new(
        r.Id, r.Name, r.Type, r.Gender, r.City, r.Country, r.Levels, r.Lang, r.LeewayDays, r.Timezone, r.Weekday,
        r.SendTime?.ToString("HH:mm:ss", CultureInfo.InvariantCulture), r.ScheduleOn, r.Enabled, Utc(r.UpdatedAt));

    public static WhatsAppRun Wire(RunRow r) => new(
        r.Id, r.ReminderId, r.From, r.To, ShownStatus(r.Status), r.Sent, r.Skipped, r.Failed, r.DryRun, r.Error, Utc(r.StartedAt), Utc(r.FinishedAt));

    public static WhatsAppMessage Wire(MessageRow m) => new(m.Mobile, m.Name, m.Missing, m.Excerpt, m.Status, m.Error, Utc(m.SentAt));

    /// <summary>The status the admin screen is told: <c>queued</c> (new on this side) is <c>running</c>.</summary>
    public static string ShownStatus(string status) => status == RunStatus.Queued ? RunStatus.Running : status;

    public static string? Utc(DateTimeOffset? instant) => instant?.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>One named field of an object; <c>default</c> (a missing value) when absent or when the element is not an object.</summary>
    public static JsonElement Field(JsonElement row, string name) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) ? value : default;

    /// <summary>PHP's <c>empty()</c> of a decoded value.</summary>
    public static bool PhpEmpty(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.False => true,
        JsonValueKind.String => v.GetString() is "" or "0",
        JsonValueKind.Number => v.GetDouble() == 0,
        JsonValueKind.Array => v.GetArrayLength() == 0,
        JsonValueKind.Object => !v.EnumerateObject().Any(),
        _ => false,
    };

    /// <summary>api_cast_value <c>int</c>: null for null, "" or a value that is not numeric.</summary>
    public static long? Int(JsonElement v)
    {
        if (v.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null || (v.ValueKind == JsonValueKind.String && v.GetString()!.Length == 0))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.Number => PhpValue.ToInteger(v),
            JsonValueKind.String when PhpValue.IsNumeric(v.GetString()!) => PhpValue.IntOfText(v.GetString()!),
            _ => null,
        };
    }
}
