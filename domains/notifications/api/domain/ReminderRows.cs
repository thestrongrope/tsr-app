using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Tsr.Notifications.Api.Domain;

/// <summary>The statuses of <c>notifier_runs.status</c> (20 characters, no database check). <c>queued</c> is new: a run an admin asked for that the worker has not started.</summary>
internal static class RunStatus
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string DryRun = "dry_run";
    public const string Failed = "failed";
    public const string NoWindow = "no_window";
    public const string Test = "test";
}

/// <summary>A <c>notifier_reminders</c> row as a run reads it.</summary>
internal sealed record ReminderRow(
    int Id,
    string Name,
    string Type,
    string Gender,
    string? City,
    string? Country,
    string Levels,
    string Lang,
    int LeewayDays,
    string Timezone,
    int? Weekday,
    TimeOnly? SendTime,
    bool ScheduleOn,
    bool Enabled,
    int? UpdatedBy,
    DateTimeOffset UpdatedAt)
{
    public ReminderTiming Timing => new(Enabled, ScheduleOn, Weekday, SendTime, Timezone);

    /// <summary>
    /// The row as JSON for <c>notifier_runs.settings_snapshot</c>, in the notifier's shape (<c>JSON.stringify(reminder)</c> of a MariaDB row with <c>dateStrings</c>: column names, <c>send_time</c> "HH:mm:ss",
    /// <c>updated_at</c> "yyyy-MM-dd HH:mm:ss" in UTC). Nothing reads it back today; it records what a run was started with.
    /// </summary>
    public string Snapshot()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream))
        {
            json.WriteStartObject();
            json.WriteNumber("id", Id);
            json.WriteString("name", Name);
            json.WriteString("type", Type);
            json.WriteString("gender", Gender);
            Nullable(json, "city", City);
            Nullable(json, "country", Country);
            json.WriteString("levels", Levels);
            json.WriteString("lang", Lang);
            json.WriteNumber("leeway_days", LeewayDays);
            json.WriteString("timezone", Timezone);
            if (Weekday is { } weekday)
            {
                json.WriteNumber("weekday", weekday);
            }
            else
            {
                json.WriteNull("weekday");
            }

            Nullable(json, "send_time", SendTime?.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            json.WriteNumber("schedule_on", ScheduleOn ? 1 : 0);
            json.WriteNumber("enabled", Enabled ? 1 : 0);
            if (UpdatedBy is { } by)
            {
                json.WriteNumber("updated_by", by);
            }
            else
            {
                json.WriteNull("updated_by");
            }

            json.WriteString("updated_at", UpdatedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Nullable(Utf8JsonWriter json, string name, string? value)
    {
        if (value is null)
        {
            json.WriteNull(name);
        }
        else
        {
            json.WriteString(name, value);
        }
    }
}

/// <summary>A run an admin asked for, claimed by the worker.</summary>
internal sealed record QueuedRun(long Id, int? ReminderId, bool DryRun);
