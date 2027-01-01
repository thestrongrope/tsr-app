namespace Tsr.Access.Api.Domain;

/// <summary>The last meeting held: when, and the zone its day is counted in.</summary>
internal sealed record HeldMeeting(DateTimeOffset StartsAt, string Timezone);

/// <summary>Where a team or group stands: overdue, on_time, when_needed, does_not_meet or not_set, and by how many days it is overdue.</summary>
internal sealed record RhythmState(string State, int? Days);

/// <summary>What one meeting says of one person.</summary>
internal sealed record Mark(int MeetingId, int Token, string Invited, string? Value, int[] StandsInFor);

/// <summary>A person's attendance: present out of the meetings that count, how many of those by a stand-in, and how many they were not marked at.</summary>
internal sealed record Share(int Present, int Of, int Represented, int NotMarked);

/// <summary>One person of one held meeting: their mark (null is not marked), whether their stand-in came for them and whether they came uninvited.</summary>
internal sealed record Came(int MeetingId, int Token, string? Value, bool Represented, bool Uninvited);

/// <summary>The rules of the meetings report (issue 200, TEAM R29 to R31, R63 to R68), with no database.</summary>
internal static class MeetingReport
{
    public const string Overdue = "overdue";
    public const string OnTime = "on_time";
    public const string NotSet = "not_set";
    private const string Present = "present";
    private const string Excused = "excused";

    /// <summary>
    /// Overdue when no held meeting is recorded for more than the rhythm's days (TEAM R66): calendar days in the zone of the last held meeting,
    /// or, before the first, UTC days from the day the rhythm was set.
    /// </summary>
    public static RhythmState StateOf(string? rhythm, DateTimeOffset? setAt, HeldMeeting? lastHeld, DateTimeOffset now)
    {
        int? limit = rhythm switch
        {
            "weekly" => 10,
            "fortnightly" => 17,
            "monthly" => 35,
            _ => null,
        };
        if (limit is not int days)
        {
            return new RhythmState(rhythm ?? NotSet, null);
        }

        var from = lastHeld is null ? DayOf(setAt!.Value, "UTC") : DayOf(lastHeld.StartsAt, lastHeld.Timezone);
        var late = DayOf(now, lastHeld?.Timezone ?? "UTC").DayNumber - from.DayNumber - days;
        return late > 0 ? new RhythmState(Overdue, late) : new RhythmState(OnTime, null);
    }

    /// <summary>The overdue, longest first; then those that meet as they should; then apart when needed, does not meet and not set. By name within each.</summary>
    public static IReadOnlyList<ReportEntry> Ordered(IEnumerable<ReportEntry> entries) =>
    [
        .. entries
            .OrderBy(e => Rank(e.State))
            .ThenByDescending(e => e.OverdueDays ?? 0)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Kind, StringComparer.Ordinal)
            .ThenBy(e => e.Id),
    ];

    /// <summary>
    /// Each invited person's share of the held meetings <paramref name="marks"/> belong to. Somebody whose stand-in came counts as present; the excused and the not marked are left out,
    /// and the not marked are counted beside. Somebody who came uninvited or was taken off is in none.
    /// </summary>
    public static IReadOnlyDictionary<int, Share> Shares(IReadOnlyList<Mark> marks)
    {
        var represented = RepresentedIn(marks);
        return marks
            .Where(m => m.Invited is MeetingPeople.ByTeam or MeetingRights.ByHand)
            .GroupBy(m => m.Token)
            .ToDictionary(person => person.Key, person => ShareOf([.. person], represented));
    }

    /// <summary>Who each of the held meetings names, as the meeting's own screen does: everybody but those taken off.</summary>
    public static IReadOnlyList<Came> Attendance(IReadOnlyList<Mark> marks)
    {
        var represented = RepresentedIn(marks);
        return
        [
            .. marks
                .Where(m => m.Invited != MeetingRights.TakenOff)
                .Select(m => new Came(
                    m.MeetingId, m.Token, m.Value, m.Value != Present && represented.Contains((m.MeetingId, m.Token)), m.Invited == MeetingPeople.Uninvited)),
        ];
    }

    private static HashSet<(int, int)> RepresentedIn(IReadOnlyList<Mark> marks) =>
        marks.Where(m => m.Value == Present).SelectMany(m => m.StandsInFor.Select(t => (m.MeetingId, Token: t))).ToHashSet();

    private static Share ShareOf(IReadOnlyList<Mark> marks, HashSet<(int, int)> represented)
    {
        var byStandIn = marks.Count(m => m.Value != Present && represented.Contains((m.MeetingId, m.Token)));
        var present = marks.Count(m => m.Value == Present) + byStandIn;
        var absent = marks.Count(m => m.Value is not null and not Present and not Excused && !represented.Contains((m.MeetingId, m.Token)));
        var notMarked = marks.Count(m => m.Value is null && !represented.Contains((m.MeetingId, m.Token)));
        return new Share(present, present + absent, byStandIn, notMarked);
    }

    private static int Rank(string state) => state switch
    {
        Overdue => 0,
        OnTime => 1,
        "when_needed" => 2,
        "does_not_meet" => 3,
        _ => 4,
    };

    private static DateOnly DayOf(DateTimeOffset at, string timezone) => DateOnly.FromDateTime(MeetingViews.LocalOf(at, timezone));
}
