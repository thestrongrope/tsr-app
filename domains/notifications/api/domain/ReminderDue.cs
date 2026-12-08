namespace Tsr.Notifications.Api.Domain;

/// <summary>What the due decision reads of a <c>notifier_reminders</c> row: switched on, scheduled, the ISO weekday (1 Monday to 7 Sunday), the time of day and the zone both are read in.</summary>
internal sealed record ReminderTiming(bool Enabled, bool ScheduleOn, int? Weekday, TimeOnly? SendTime, string Timezone);

/// <summary>
/// When a WhatsApp reminder is due. PHP: <c>web/models/reminderschedule.php</c> <c>latestSlot</c> (:51) and <c>dueSlot</c> (:84). Pure: the caller passes the clock and the start of the latest scheduled run.
/// The wall clock is read in the reminder's own zone each time, so a daylight saving change keeps 1 pm at 1 pm (a wall time the change skips lands forward, as PHP's <c>setTime</c> does; <see cref="WallClock"/>).
/// An invalid day, time or zone is "nothing due", never an error (PHP returns null).
/// </summary>
internal static class ReminderDue
{
    /// <summary>reminderschedule.php GRACE_SECONDS (:35): a slot the worker was not running for is still run if it is no more than this old.</summary>
    public const int GraceSeconds = 7200;

    /// <summary>reminderschedule.php latestSlot (:51): the latest moment at or before <paramref name="now"/> that is the reminder's weekday and time in its zone; null without a usable day, time or zone.</summary>
    public static DateTimeOffset? LatestSlot(ReminderTiming reminder, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        if (reminder.Weekday is not (>= 1 and <= 7) || reminder.SendTime is null)
        {
            return null;
        }

        var zone = WallClock.Zone(reminder.Timezone);
        if (zone is null)
        {
            return null;
        }

        return ScheduleNextRun.LatestSlot(reminder.Weekday.Value, reminder.SendTime.Value.Hour, reminder.SendTime.Value.Minute, zone, now);
    }

    /// <summary>
    /// reminderschedule.php dueSlot (:84): the slot to run now, or null when the reminder is off or not scheduled, has no usable slot, its latest slot is more than two hours old (exactly two hours is still due),
    /// or a scheduled run already began at or after it (<paramref name="lastScheduledRunStartedAt"/>, see <c>WhatsAppLedger.LastScheduledStartAsync</c>).
    /// </summary>
    public static DateTimeOffset? DueSlot(ReminderTiming reminder, DateTimeOffset now, DateTimeOffset? lastScheduledRunStartedAt)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        if (!reminder.Enabled || !reminder.ScheduleOn)
        {
            return null;
        }

        var slot = LatestSlot(reminder, now);
        if (slot is null || (now - slot.Value).TotalSeconds > GraceSeconds)
        {
            return null;
        }

        if (lastScheduledRunStartedAt is { } last && last >= slot.Value)
        {
            return null;
        }

        return slot;
    }
}
