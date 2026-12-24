using System.Globalization;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// One class's sessions, newest day first, for the screen (GET /reports/class-sessions/{class_id}) and the download (its /download). PHP: mis.php getClassSessionHistory. Guard: reports:read with no target (any scope passes), checked by the caller.
/// A class that is missing, closed or out of the caller's reach gives no sessions (PHP does not say which classes exist). Queries: the class's gender, the scope's ids (that class only), the sessions (and for a period, the slot dates).
/// Over a period the sessions are the rows behind the Class summary's figures (issue 416): attendance and subjects count on held sessions only, and every session, held or not, covers one slot (<see cref="UnfilledSlots"/>).
/// Change these conditions and <see cref="SummaryRows"/> together.
/// Copied: the reach is asked for the class's OWN gender (a gender administrator reaches only their gender's classes, a coordinator the assigned ones); the quran text is "surah" and ":verse" only when the verse is not empty
/// (so a verse of 0 shows as ":0", a missing surah as ""); a topic that is missing is "". Deviation: at most 5000 sessions (PHP has no bound).
/// </summary>
internal static class ClassSessionHistory
{
    private const int MaxSessions = 5000;

    internal sealed record Item(
        string Date, bool Held, string? Reason, string Quran, string Arabic, string Aqaed, string Ahkam, string Akhlaq, string Other, int? Duration, int Present, int Marked, IReadOnlyList<string> Subjects);

    /// <summary>A period's sessions and the slot days no session covers, both empty for a class that gives nothing.</summary>
    internal sealed record Period(IReadOnlyList<Item> Sessions, IReadOnlyList<string> NotFilled);

    private sealed record Row(
        DateOnly ConductedOn, short Conducted, string? Reason, int? Surah, int? Verse, string? Arabic, string? Aqaed, string? Ahkam, string? Akhlaq, string? Other,
        int? Duration, int Present, int Marked, bool TaughtArabic, bool TaughtAqaed, bool TaughtAhkam, bool TaughtAkhlaq, bool TaughtOther);

    /// <summary>Every session of the class.</summary>
    public static async Task<IReadOnlyList<Item>> LoadAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, long classId, CancellationToken ct)
    {
        var reached = await ReachesAsync(db, permissions, caller, classId, ct);
        return reached ? [.. (await RowsAsync(db, classId, DateOnly.MinValue, DateOnly.MaxValue, ct)).Select(ToItem)] : [];
    }

    /// <summary>The sessions of the days <paramref name="from"/> to <paramref name="to"/>, and the slot days of that period without a form.</summary>
    public static async Task<Period> LoadPeriodAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, long classId, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        if (!await ReachesAsync(db, permissions, caller, classId, ct))
        {
            return new Period([], []);
        }

        var rows = await RowsAsync(db, classId, from, to, ct);
        var slots = await SummaryRows.SlotsAsync(db, classId, from, to, today, ct);
        var unfilled = UnfilledSlots.Of(slots, rows.Select(r => r.ConductedOn));
        return new Period([.. rows.Select(ToItem)], [.. unfilled.Select(Day)]);
    }

    private static async Task<bool> ReachesAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, long classId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(permissions);
        ArgumentNullException.ThrowIfNull(caller);
        var genders = await db.ListAsync($"""select coalesce(gender, 0) as "Gender" from classes.classes where id = {classId} limit 1""", r => r.Int("Gender"), ct);
        if (genders.Count == 0)
        {
            return false;
        }

        var reach = await permissions.ReachAsync(caller, "reports:read", ct);
        var reachable = await ReportScope.Of(reach, genders[0]).ClassIdsAsync(db, classId, ct);
        return reachable.Length > 0;
    }

    private static async Task<List<Row>> RowsAsync(NpgsqlDataSource db, long classId, DateOnly from, DateOnly to, CancellationToken ct) =>
        await db.ListAsync(
            $"""
            select s.conducted_on as "ConductedOn", s.conducted as "Conducted", s.non_conduction_reason::text as "Reason", s.quran_recitation_surah as "Surah", s.quran_recitation_verse as "Verse",
                   s.arabic_topic::text as "Arabic", s.aqaed_topic::text as "Aqaed", s.ahkam_topic::text as "Ahkam", s.akhlaq_topic::text as "Akhlaq", s.other_topic::text as "Other",
                   s.duration as "Duration", m.present as "Present", m.marked as "Marked",
                   coalesce(s.conducted = 1 and s.arabic_conducted in ('1', 'Y'), false) as "TaughtArabic",
                   coalesce(s.conducted = 1 and s.aqaed_conducted in ('1', 'Y'), false) as "TaughtAqaed",
                   coalesce(s.conducted = 1 and s.ahkam_conducted in ('1', 'Y'), false) as "TaughtAhkam",
                   coalesce(s.conducted = 1 and s.akhlaq_conducted in ('1', 'Y'), false) as "TaughtAkhlaq",
                   coalesce(s.conducted = 1 and s.other_conducted in ('1', 'Y'), false) as "TaughtOther"
            from classes.class_sessions s
            cross join lateral (
                select count(ca.id)::int as marked, coalesce(sum(ca.present), 0)::int as present
                from classes.class_attendance ca
                where ca.session_id = s.id and s.conducted = 1) m
            where s.class_id = {classId} and s.conducted_on >= {from} and s.conducted_on <= {to}
            order by s.conducted_on desc, s.id desc
            limit {MaxSessions}
            """,
            r => new Row(
                r.Date("ConductedOn"), r.Short("Conducted"), r.TextOrNull("Reason"), r.IntOrNull("Surah"), r.IntOrNull("Verse"),
                r.TextOrNull("Arabic"), r.TextOrNull("Aqaed"), r.TextOrNull("Ahkam"), r.TextOrNull("Akhlaq"), r.TextOrNull("Other"),
                r.IntOrNull("Duration"), r.Int("Present"), r.Int("Marked"),
                r.Bool("TaughtArabic"), r.Bool("TaughtAqaed"), r.Bool("TaughtAhkam"), r.Bool("TaughtAkhlaq"), r.Bool("TaughtOther")),
            ct);

    private static Item ToItem(Row row)
    {
        var quran = row.Surah?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (quran.Length > 0 && row.Verse is not null)
        {
            quran += ":" + row.Verse.Value.ToString(CultureInfo.InvariantCulture);
        }

        return new Item(
            Day(row.ConductedOn), row.Conducted == 1, PhpCast.StrOrNull(row.Reason), quran,
            PhpCast.Str(row.Arabic), PhpCast.Str(row.Aqaed), PhpCast.Str(row.Ahkam), PhpCast.Str(row.Akhlaq), PhpCast.Str(row.Other),
            row.Duration, row.Present, row.Marked, SubjectsOf(row));
    }

    private static string[] SubjectsOf(Row row)
    {
        (bool Taught, string Name)[] subjects = [(row.TaughtArabic, "arabic"), (row.TaughtAqaed, "aqaed"), (row.TaughtAhkam, "ahkam"), (row.TaughtAkhlaq, "akhlaq"), (row.TaughtOther, "other")];
        return [.. subjects.Where(s => s.Taught).Select(s => s.Name)];
    }

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
