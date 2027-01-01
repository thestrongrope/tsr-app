using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

// The shapes of the meeting routes (spec/api.yaml).

internal sealed record MeetingOf(int Id, string Name);

internal class MeetingSummary
{
    public int Id { get; set; }

    public MeetingOf? Team { get; set; }

    public MeetingOf? Group { get; set; }

    [JsonPropertyName("starts_at")]
    public string StartsAt { get; set; } = string.Empty;

    public string Date { get; set; } = string.Empty;

    public string Time { get; set; } = string.Empty;

    public string Timezone { get; set; } = string.Empty;

    [JsonPropertyName("length_minutes")]
    public int LengthMinutes { get; set; }

    public string? Place { get; set; }

    public string? Link { get; set; }

    public string Status { get; set; } = string.Empty;

    [JsonPropertyName("cancel_reason")]
    public string? CancelReason { get; set; }

    public bool Repeats { get; set; }

    public bool Invited { get; set; }

    [JsonPropertyName("can_change")]
    public bool CanChange { get; set; }

    [JsonPropertyName("can_cancel")]
    public bool CanCancel { get; set; }

    [JsonPropertyName("can_record")]
    public bool CanRecord { get; set; }

    public bool Waiting { get; set; }
}

internal sealed class MeetingDetail : MeetingSummary
{
    public string? Agenda { get; set; }

    [JsonPropertyName("led_by")]
    public string? LedBy { get; set; }

    [JsonPropertyName("led_by_number")]
    public int? LedByNumber { get; set; }

    [JsonPropertyName("repeat_until")]
    public string? RepeatUntil { get; set; }

    public string? Minutes { get; set; }

    public IReadOnlyList<MeetingPersonView> People { get; set; } = [];
}

/// <summary><paramref name="Number"/> is null but for those who may record the meeting.</summary>
internal sealed record MeetingPersonView(
    int? Number, string Name, string Invited, string? Mark, [property: JsonPropertyName("stands_in_for")] IReadOnlyList<string> StandsInFor, bool Represented, bool You);

internal sealed record MeetingsAnswer(IReadOnlyList<MeetingSummary> Meetings);

internal sealed record MeetingAnswer(MeetingDetail Meeting);

internal sealed record MeetingPersonName(string Name);

/// <summary>A meeting as its caller sees it.</summary>
internal static class MeetingViews
{
    private const string DateFormat = "yyyy-MM-dd";

    public static MeetingSummary Summary(SeenMeeting seen, DateTimeOffset now) => Fill(new MeetingSummary(), seen, now);

    /// <summary>The whole meeting with its people. Member numbers only for those who may record it.</summary>
    public static async Task<MeetingDetail> DetailAsync(DbTx tx, TimeProvider clock, int token, SeenMeeting seen, CancellationToken ct)
    {
        var meeting = seen.Row;
        var detail = Fill(new MeetingDetail(), seen, clock.GetUtcNow());
        var expected = meeting.Status == MeetingRights.Planned ? await MeetingPeople.ComputedAsync(tx, meeting.TeamId, meeting.GroupId, ct) : [];
        var invited = MeetingPeople.Invited(meeting.Status, expected, await MeetingPeople.RowsAsync(tx, meeting.Id, ct));
        var names = await NamesAsync(tx, [.. invited.Select(p => p.Token), .. invited.SelectMany(p => p.StandsInFor), meeting.LedBy ?? 0], ct);
        detail.Agenda = meeting.Agenda;
        detail.Minutes = meeting.Minutes;
        detail.LedBy = meeting.LedBy is int leader ? names.GetValueOrDefault(leader, string.Empty) : null;
        detail.LedByNumber = seen.Right.Records ? meeting.LedBy : null;
        detail.RepeatUntil = await RepeatUntilAsync(tx, meeting.Series, ct);
        detail.People = People(invited, names, token, seen.Right.Records);
        return detail;
    }

    /// <summary>Commits the write and answers the meeting as the caller now sees it, read inside the same transaction.</summary>
    public static async Task<IResult> CommitAsync(DbTx tx, TimeProvider clock, int token, int meetingId, CancellationToken ct)
    {
        var seen = await MeetingStore.FindAsync(tx, token, meetingId, ct)
            ?? throw new InvalidOperationException("A meeting just written cannot be read by its writer.");
        var detail = await DetailAsync(tx, clock, token, seen, ct);
        await tx.CommitAsync(ct);
        return Answer(detail);
    }

    public static IResult Answer(MeetingDetail detail) => Results.Json(new MeetingAnswer(detail), AccessJson.Answers.MeetingAnswer);

    public static async Task<IReadOnlyDictionary<int, string>> NamesAsync(DbTx tx, int[] tokens, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select distinct on (v.token) v.token as "Token", coalesce(v.name, '')::text as "Name"
            from membership.v_members v
            where v.token = any({tokens}) and v.token > 0
            order by v.token, v.user_id
            """,
            row => (Token: row.Int("Token"), Name: PhpText.HtmlDecode(row.Text("Name"))),
            ct);
        return rows.ToDictionary(r => r.Token, r => r.Name);
    }

    private static T Fill<T>(T view, SeenMeeting seen, DateTimeOffset now)
        where T : MeetingSummary
    {
        var meeting = seen.Row;
        var local = LocalOf(meeting.StartsAt, meeting.Timezone);
        var planned = meeting.Status == MeetingRights.Planned;
        view.Id = meeting.Id;
        view.Team = meeting.TeamId is int team ? new MeetingOf(team, meeting.TeamName!) : null;
        view.Group = meeting.GroupId is int group ? new MeetingOf(group, meeting.GroupName!) : null;
        view.StartsAt = meeting.StartsAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        view.Date = local.ToString(DateFormat, CultureInfo.InvariantCulture);
        view.Time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        view.Timezone = meeting.Timezone;
        view.LengthMinutes = meeting.Length;
        view.Place = meeting.Place;
        view.Link = meeting.Link;
        view.Status = meeting.Status;
        view.CancelReason = meeting.CancelReason;
        view.Repeats = meeting.Series is not null;
        view.Invited = seen.Right.Invited;
        view.CanChange = planned && seen.Right.Changes;
        view.CanCancel = planned && seen.Right.Records;
        view.CanRecord = meeting.Status != MeetingStore.Cancelled && seen.Right.Records && meeting.StartsAt <= now;
        view.Waiting = planned && seen.Right.Records && meeting.StartsAt.AddMinutes(meeting.Length) <= now;
        return view;
    }

    /// <summary>The wall time of a meeting in its own zone.</summary>
    public static DateTime LocalOf(DateTimeOffset startsAt, string timezone) =>
        WallClock.Local(startsAt, ZoneOf(timezone));

    /// <summary>A stored zone: it was checked when it was written.</summary>
    public static TimeZoneInfo ZoneOf(string timezone) =>
        WallClock.Zone(timezone) ?? throw new InvalidOperationException("A meeting's time zone is not one this server knows.");

    private static async Task<string?> RepeatUntilAsync(DbTx tx, string? series, CancellationToken ct)
    {
        if (series is null)
        {
            return null;
        }

        var last = await tx.ListAsync(
            $"""
            select starts_at as "StartsAt", timezone::text as "Timezone" from access.meetings
            where series = {series}::uuid and status <> 'cancelled'
            order by starts_at desc limit 1
            """,
            row => (StartsAt: row.Instant("StartsAt"), Timezone: row.Text("Timezone")),
            ct);
        return last.Count == 0 ? null : LocalOf(last[0].StartsAt, last[0].Timezone).ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    // By name, then number. A coordinator who is not present while their stand-in is counts as represented: worked out, never stored.
    private static IReadOnlyList<MeetingPersonView> People(IReadOnlyList<PersonRow> invited, IReadOnlyDictionary<int, string> names, int token, bool numbers)
    {
        var represented = invited.Where(p => p.Mark == "present").SelectMany(p => p.StandsInFor).ToHashSet();
        return
        [
            .. invited
                .OrderBy(p => names.GetValueOrDefault(p.Token, string.Empty), StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Token)
                .Select(p => new MeetingPersonView(
                    numbers ? p.Token : null,
                    names.GetValueOrDefault(p.Token, string.Empty),
                    p.Invited,
                    p.Mark,
                    [.. p.StandsInFor.Select(t => names.GetValueOrDefault(t, string.Empty)).Order(StringComparer.OrdinalIgnoreCase)],
                    p.Mark != "present" && represented.Contains(p.Token),
                    p.Token == token)),
        ];
    }
}
