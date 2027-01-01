using System.Text.Json.Serialization;

namespace Tsr.Access.Api.Domain;

// The shapes of the meeting report (spec/api.yaml). None of them holds minutes, agenda, place or link (TEAM R39).

/// <summary>One team or group in the report. Dates are those of the meeting's own zone.</summary>
internal sealed record ReportEntry(
    string Kind,
    int Id,
    string Name,
    int Gender,
    string? Rhythm,
    string State,
    [property: JsonPropertyName("overdue_days")] int? OverdueDays,
    [property: JsonPropertyName("last_held")] string? LastHeld,
    string? Next,
    int Waiting,
    [property: JsonPropertyName("cancelled_reason")] string? CancelledReason);

internal sealed record MeetingReportAnswer(IReadOnlyList<int> Genders, IReadOnlyList<ReportEntry> Entries);

/// <summary>A past meeting: held, cancelled with its reason, or waiting to be recorded.</summary>
internal sealed record ReportMeeting(string Date, string Time, string Timezone, string State, string? Reason);

internal sealed record ReportShare(string Name, int Present, int Of, int Represented, [property: JsonPropertyName("not_marked")] int NotMarked);

internal sealed record MeetingReportOfAnswer(ReportEntry Entry, IReadOnlyList<ReportMeeting> Meetings, IReadOnlyList<ReportShare> People);
