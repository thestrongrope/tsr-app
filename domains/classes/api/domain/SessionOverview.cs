using System.Globalization;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// How many sessions each class has recorded and what the last one covered, for GET /reports/class-sessions and the saved report Class sessions. PHP: mis.php getClassSessionsReport (:2140), which loads every session of every class, twice, and counts in PHP.
/// Copied: classes whose level or teacher row is missing are still listed (left joins; a teacher's number held by two accounts gives the class twice), "last" is the session with the latest day (the later id on a tie).
/// MariaDB to PostgreSQL: a NULL level order sorts first (nulls first).
/// </summary>
internal static class SessionOverview
{
    internal sealed record Row(
        int Id, string Code, string? Level, string? Teacher, int Total, DateOnly? LastOn, int? Surah, int? Verse, string? Arabic, string? Aqaed, string? Ahkam, string? Akhlaq, string? Other)
    {
        /// <summary>The last session's "surah", and ":verse" only when the verse is not 0 (unlike the history route); null without a session.</summary>
        public string? Quran => LastOn is null
            ? null
            : (Surah?.ToString(CultureInfo.InvariantCulture) ?? string.Empty) + (Verse is null or 0 ? string.Empty : ":" + Verse.Value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>The classes in level order, then by code.</summary>
    public static async Task<List<Row>> RowsAsync(NpgsqlDataSource db, int[] ids, CancellationToken ct) =>
        await db.ListAsync(
            $"""
                select c.id as "Id", c.code::text as "Code", cl.name::text as "Level", u.name::text as "Teacher",
                       (select count(1) from classes.class_sessions s where s.class_id = c.id)::int as "Total",
                       to_char(last.conducted_on, 'YYYY-MM-DD') as "LastOn", last.quran_recitation_surah as "Surah", last.quran_recitation_verse as "Verse",
                       last.arabic_topic::text as "Arabic", last.aqaed_topic::text as "Aqaed", last.ahkam_topic::text as "Ahkam", last.akhlaq_topic::text as "Akhlaq", last.other_topic::text as "Other"
                from classes.classes c
                left join classes.class_levels cl on cl.id = c.class_level_id
                left join membership.v_members u on u.token = c.teacher
                left join lateral (
                    select s.conducted_on, s.quran_recitation_surah, s.quran_recitation_verse, s.arabic_topic, s.aqaed_topic, s.ahkam_topic, s.akhlaq_topic, s.other_topic
                    from classes.class_sessions s where s.class_id = c.id order by s.conducted_on desc, s.id desc limit 1) last on true
                where c.id = any({ids})
                order by cl.sort_order nulls first, c.code
                """,
            r => new Row(
                r.Int("Id"), r.Text("Code"), r.TextOrNull("Level"), r.TextOrNull("Teacher"), r.Int("Total"), r.DayOrNull("LastOn"), r.IntOrNull("Surah"), r.IntOrNull("Verse"),
                r.TextOrNull("Arabic"), r.TextOrNull("Aqaed"), r.TextOrNull("Ahkam"), r.TextOrNull("Akhlaq"), r.TextOrNull("Other")),
            ct);
}
