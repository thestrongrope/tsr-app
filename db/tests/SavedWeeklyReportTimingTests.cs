using System.Diagnostics;
using System.Net;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The saved reports of the weekly check at the assumed real size, on invented rows: 700 active gents classes, 60,000 sessions with 10 marks each, 100 standard MCQs a level and 20 copies a class.
/// Explicit, because the seed takes minutes; run it by name: <c>dotnet test db/tests --filter "FullyQualifiedName~SavedWeeklyReportTimingTests" --logger "console;verbosity=detailed"</c>.
/// </summary>
[Explicit("A measurement: run it by name")]
public sealed class SavedWeeklyReportTimingTests
{
    private const string Today = "2026-12-16";
    private const int Classes = 700;

    private static async Task SeedAsync()
    {
        await SavedWeeklyWorld.SeedAsync(Today);
        var week = Sunday(Today);
        foreach (var statement in new[]
        {
            "truncate classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.classes, assessment.spot_quizzes, assessment.standard_mcqs restart identity cascade",
            "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, city, country, location, created_by, started_on) "
            + $"select 100000 + g, 'T-' || g, 1, 't' || g, 'Class', 1 + g % 4, {TeacherAlif}, 1, 'Offline', 'A', 'City ' || g % 40, 'Country ' || g % 5, 'Hall', {Super}, date '2019-01-07' from generate_series(1, {Classes}) g",
            $"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) select id, 1, 18, 0, 'Asia/Kolkata', {Super} from classes.classes",
            // Monday by Monday back from week 0; every seventeenth not held, every eleventh filled five days late. In fifty classes, one has no form in week 0 and one is not held in weeks 0 to 2.
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, created_by, created_at) "
            + $"select 100000 + 1 + n % {Classes}, {TeacherAlif}, d, (n % 17 <> 0 and not (n % {Classes} % 50 = 2 and n / {Classes} < 3))::int, case when n % 13 = 0 then 'N' else 'Y' end, 'Y', 'Y', 'Y', {Super}, (d + case when n % 11 = 0 then 5 else 0 end) + time '12:00' at time zone 'UTC' "
            + $"from (select n, date '{Iso(week.AddDays(1))}' - 7 * (n / {Classes}) as d from generate_series(0, 59999) n) s where not (n % {Classes} % 50 = 1 and n / {Classes} = 0)",
            "insert into classes.class_attendance (session_id, token, present) select s.id, 900000 + m, (s.class_id % 50 <> 4 and (s.id + m) % 3 > 0)::int from classes.class_sessions s, generate_series(1, 10) m",
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order, created_by) "
            + $"select 'T' || l || '-' || g, 1, l, 'Topic', 'Subject', 'Lesson', 'MCQ ' || g, g, {Super} from generate_series(1, 4) l, generate_series(1, 100) g",
            "insert into assessment.spot_quizzes (id, code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, topic, published_at, published_by, created_by) "
            + "select row_number() over (), 'Q' || row_number() over (), 'T' || c.class_level_id || '-' || g, 1, c.class_level_id, 'q', c.id, 1, 'Topic', "
            + $"case when g % 4 = 0 then null else now() end, case when g % 4 = 0 then null else {TeacherAlif} end, {TeacherAlif} from classes.classes c, generate_series(1, 20) g",
            "analyze",
        })
        {
            await TestDatabase.ExecuteAsync(statement);
        }
    }

    [Test]
    public async Task Each_report_answers_within_two_seconds_and_one_class_within_half_a_second()
    {
        await SeedAsync();
        using var kit = Kit(new FixedClock(At(Today)));
        // The first request starts the host.
        await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/nope");
        var slow = new List<string>();
        foreach (var (key, figure, asked) in new (string Key, string? Figure, string Asked)[]
        {
            ("forms-not-filled", null, ""), ("forms-late", "late", ""), ("classes-not-held", "finding", ""), ("subjects-not-taught", "finding", ""), ("low-attendance", "finding", ""),
            ("pending-work", "mcqExpected", ""), ("pending-work", null, "?from=2025-12-15&to=2026-12-15"), ("mcq-adherence", "expected", ""),
            ("class-sessions", "period", ""), ("class-sessions", "period", "?from=2025-12-15&to=2026-12-15"), ("subjects-taught", null, ""), ("active-teachers", null, ""),
        })
        {
            var (listed, id) = await TimeAsync(kit, key + asked, 2000, slow);
            Assert.That(listed, Is.GreaterThan(0), key + " lists nothing, so its time says nothing");
            if (figure is not null)
            {
                await TimeAsync(kit, $"{key}/rows/{id}?figure={figure}", 500, slow);
            }
        }

        const string Figures = "\"expected\",\"held\",\"attendance\",\"late\",\"mcqAdherence\"";
        foreach (var body in new[] { $$"""{"columns":["class",{{Figures}}],"orderBy":"attendance"}""", $$"""{"columns":[{{Figures}}],"groupBy":"city"}""" })
        {
            foreach (var asked in new[] { "", "?from=2025-12-15&to=2026-12-15" })
            {
                await TimeAsync(kit, "preview" + asked, 2000, slow, body);
            }
        }

        Assert.That(slow, Is.Empty);
    }

    // The rows answered and, for a report, the id of its first class.
    private static async Task<(int Rows, int FirstId)> TimeAsync(MembershipTestKit kit, string url, int most, List<string> slow, string? body = null)
    {
        var watch = Stopwatch.StartNew();
        var reply = await kit.SendAsync(Super, body is null ? HttpMethod.Get : HttpMethod.Post, "/saved-reports/" + url, body);
        var took = watch.ElapsedMilliseconds;
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + reply.Body);
        var rows = reply.Json!["rows"]!.AsArray();
        await TestContext.Progress.WriteLineAsync($"TIMING {url}: {rows.Count} rows, {took} ms");
        if (took > most)
        {
            slow.Add($"{url}: {took} ms (at most {most})");
        }

        return (rows.Count, rows.Count > 0 && rows[0]!["id"] is { } first ? first.GetValue<int>() : 0);
    }
}
