using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// Class sessions, Subjects taught and Active teachers as saved reports (issue 504, step 3c), through the API as the limited role on <see cref="SavedWeeklyWorld"/> with verses, topics and enrolments added:
/// the rows, order and texts of the reports they replace, and a written table, because equality alone passes when shared code is wrong.
/// </summary>
public sealed class SavedClassListTests
{
    private const string Today = "2026-12-16";
    private const string Sessions = "/saved-reports/class-sessions";
    private const string Subjects = "/saved-reports/subjects-taught";
    private const string Teachers = "/saved-reports/active-teachers";

    // Narrow holds reports:read for everyone but only its assigned classes: the old reports show it every class, a saved report never does.
    private static readonly int[] SameAsOld = [.. Readers.Where(r => r != Narrow)];

    private static readonly string[] OldSessionFields =
        ["class", "level", "teacher", "totalSessions", "lastDate", "lastQuran", "lastArabic", "lastAqaed", "lastAhkam", "lastAkhlaq", "lastOther"];

    private static readonly string[] SessionColumns = ["class", "level", "teacher", "sessions", "lastOn", "quran", "arabic", "aqaed", "ahkam", "akhlaq", "other"];
    private static readonly string[] OldTeacherFields = ["name", "maxLevel", "totalClasses", "conductingClasses", "attendingClass", "selfTeacher"];
    private static readonly string[] Topics = ["arabic", "aqaed", "ahkam", "akhlaq", "other"];

    private readonly FakeRenderer renderer = new();
    private FixedClock clock = null!;
    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start()
    {
        clock = new FixedClock(At(Today));
        kit = Kit(clock, services => services.AddSingleton<IPdfRenderer>(renderer));
    }

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    // Last sessions: WK-1 at 2:255, WK-2 at 3 with a verse of 0, WK-5 at 36 without a verse. WK-6 is taught by a ladies member. Alif attends WK-2; Ba attends WK-1 and has left WK-5.
    [SetUp]
    public async Task SetUpAsync()
    {
        clock.Now = At(Today);
        await SeedAsync(Today);
        await TestDatabase.ExecuteAsync(
            "update classes.class_sessions set duration = 40, arabic_topic = 'Verbs', quran_recitation_surah = 2, quran_recitation_verse = 255 where class_id = 98601; "
            + "update classes.class_sessions set quran_recitation_surah = 3, quran_recitation_verse = 0, aqaed_topic = 'Tawhid' where class_id = 98602; "
            + "update classes.class_sessions set quran_recitation_surah = 36, quran_recitation_verse = null where class_id = 98605; "
            + $"update classes.classes set teacher = {TeacherLady} where id = 98606; "
            + $"insert into classes.class_students (class_id, token_no, status, removed_at) values (98602, {TeacherAlif}, 'A', null), (98601, {TeacherBa}, 'A', null), (98605, {TeacherBa}, 'A', now())");
    }

    private async Task<JsonNode> GetAsync(int caller, string url)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, url);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + reply.Body);
        return reply.Json!;
    }

    private static string Text(JsonNode? node) => node switch
    {
        null => string.Empty,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => node.ToJsonString(),
    };

    private static List<string> Lines(JsonNode answer) => [.. answer["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Text)))];

    /// <summary>The cells of these columns only, by key.</summary>
    private static List<string> Only(JsonNode report, params string[] keys)
    {
        var at = report["columns"]!.AsArray().Select((c, i) => (Key: Text(c!["key"]), i)).ToDictionary(c => c.Key, c => c.i);
        return [.. report["rows"]!.AsArray().Select(r => string.Join('|', keys.Select(k => Text(r!["cells"]![at[k]]))))];
    }

    private static List<string> Old(JsonNode? rows, IEnumerable<string> fields) => [.. rows!.AsArray().Select(r => string.Join('|', fields.Select(f => Text(r![f]))))];

    private static async Task CompareAsync(Func<int, int, Task<(List<string> Old, List<string> New)>> read)
    {
        var compared = 0;
        foreach (var reader in SameAsOld)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var (old, now) = await read(reader, gender);
                Assert.That(now, Is.EqualTo(old), $"reader {reader}, gender {gender}");
                compared += old.Count;
            }
        }

        Assert.That(compared, Is.GreaterThan(5));
    }

    // ---- Class sessions ----

    [Test]
    public Task TC_REP_R54_01_every_reader_and_gender_gets_the_classes_order_and_last_session_of_the_old_report() =>
        CompareAsync(async (reader, gender) => (
            Old((await GetAsync(reader, $"/reports/class-sessions?gender={gender}"))["classes"], OldSessionFields),
            Only(await GetAsync(reader, $"{Sessions}?gender={gender}"), SessionColumns)));

    [Test]
    public async Task TC_REP_R54_02_without_dates_it_gives_all_sessions_and_those_of_the_last_28_days_as_written()
    {
        var report = await GetAsync(Super, Sessions);

        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-18","to":"2026-12-15","canChange":true}"""));
        // All sessions, those of the period, the last one's day and verse, then its topics.
        Assert.That(Lines(report), Is.EqualTo((string[])
        [
            "WK-11|SALMAN|Wk Teacher Ba|10|4|2026-12-09||||||", "WK-3|SALMAN|Wk Teacher Alif|9|3|2026-12-07||||||", "WK-2|ABUZAR|Wk Teacher Ba|8|2|2026-11-30|3||Tawhid|||",
            "WK-1|MIQDAD|Wk Teacher Alif|9|3|2026-12-07|2:255|Verbs||||", "WK-4|MIQDAD|Wk Teacher Ba|9|3|2026-12-07||||||", "WK-5|MIQDAD|Wk Teacher Alif|9|3|2026-12-07|36|||||",
            "WK-7|MIQDAD||9|3|2026-12-07||||||", "WK-6|BILAL|Wk Teacher Lady|9|3|2026-12-07||||||",
        ]));
        Assert.That(report["rows"]!.AsArray().Select(r => r!.AsObject().ContainsKey("message")), Has.All.False);
        Assert.That(Only(await GetAsync(Super, Sessions + "?search=WK-11&from=2026-12-09&to=2026-12-09"), "sessions", "period"), Is.EqualTo((string[])["10|1"]));
    }

    [Test]
    public async Task TC_REP_R54_02_a_class_without_a_session_is_listed_with_none()
    {
        await TestDatabase.ExecuteAsync("delete from classes.class_sessions where class_id = 98604");

        Assert.That(Lines(await GetAsync(Super, Sessions + "?search=WK-4")), Is.EqualTo((string[])["WK-4|MIQDAD|Wk Teacher Ba|0|0|||||||"]));
    }

    [Test]
    public async Task TC_REP_R54_03_the_period_opens_as_many_sessions_as_it_says()
    {
        var report = await GetAsync(Super, Sessions);
        foreach (var row in report["rows"]!.AsArray())
        {
            var behind = await GetAsync(Super, $"{Sessions}/rows/{Text(row!["id"])}?figure=period");
            Assert.That(behind["rows"]!.AsArray(), Has.Count.EqualTo(row["cells"]![4]!.GetValue<int>()), Text(row["cells"]![0]));
        }

        // The day, held or not, the verse, the subjects, minutes, present, marked and why not.
        Assert.That(Lines(await GetAsync(Super, Sessions + "/rows/98601?figure=period"))[0], Is.EqualTo("2026-12-07|Held|2:255|Arabic: Verbs; Aqaed; Ahkam; Akhlaq|40|3|3|"));
        Assert.That(Lines(await GetAsync(Super, Sessions + "/rows/98602?figure=period"))[0], Is.EqualTo("2026-11-30|Held|3|Arabic; Aqaed: Tawhid; Ahkam; Akhlaq||0|0|"));
        Assert.That(Lines(await GetAsync(Super, Sessions + "/rows/98604?figure=period"))[0], Is.EqualTo("2026-12-07|Not held||||||Holiday"));
        Assert.That((await kit.SendAsync(Super, HttpMethod.Get, Sessions + "/rows/98601?figure=sessions")).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    // ---- Subjects taught ----

    private static string OldWeek(JsonNode? r)
    {
        var heldOn = DateOnly.ParseExact(Text(r!["heldOn"]), "dd MMM yyyy", CultureInfo.InvariantCulture);
        return string.Join('|', new[] { Text(r["class"]), Text(r["level"]), Text(r["teacher"]), Iso(heldOn) }.Concat(Topics.Select(t => Text(r[t]))));
    }

    [TestCase("11-2026", "11-2026", "2026-11-01", "2026-11-30")]
    [TestCase("12-2026", "12-2026", "2026-12-01", "2026-12-31")]
    [TestCase("01-2026", "11-2026", "2026-01-01", "2026-11-30")]
    public Task TC_REP_R55_01_every_reader_and_gender_gets_the_weeks_order_and_topics_of_the_old_report(string fromMonth, string toMonth, string from, string to) =>
        CompareAsync(async (reader, gender) => (
            [.. (await GetAsync(reader, $"/reports/subject-conduction?gender={gender}&from={fromMonth}&to={toMonth}"))["rows"]!.AsArray().Select(OldWeek)],
            Only(await GetAsync(reader, $"{Subjects}?gender={gender}&from={from}&to={to}"), ["class", "level", "teacher", "heldOn", .. Topics])));

    [Test]
    public async Task TC_REP_R55_02_a_week_is_one_row_with_the_topics_of_its_classes_as_written()
    {
        await TestDatabase.ExecuteAsync("update classes.class_sessions set arabic_topic = 'Nouns' where class_id = 98611 and conducted_on = date '2026-12-07'");

        var report = await GetAsync(Super, Subjects + "?level=SALMAN");

        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-18","to":"2026-12-15","canChange":true}"""));
        // The week, Monday to Sunday, the last class in it, then what was taught. WK-3 was not held in the period.
        Assert.That(Lines(report), Is.EqualTo((string[])
        [
            "WK-11|SALMAN|Wk Teacher Ba|23 Nov to 29 Nov 2026|2026-11-23|Conducted|Conducted|Conducted|Conducted|",
            "WK-11|SALMAN|Wk Teacher Ba|30 Nov to 6 Dec 2026|2026-11-30|Conducted|Conducted|Conducted|Conducted|",
            "WK-11|SALMAN|Wk Teacher Ba|7 Dec to 13 Dec 2026|2026-12-09|Nouns; Conducted|Conducted|Conducted|Conducted|",
        ]));
        Assert.That(report["columns"]!.AsArray().Select(c => Text(c!["opens"])), Has.All.EqualTo("false"));
    }

    [Test]
    public async Task TC_REP_R55_03_the_week_across_New_Year_is_one_row()
    {
        clock.Now = At("2027-01-20");
        await TestDatabase.ExecuteAsync("delete from classes.class_sessions where class_id = 98601");
        await SessionAsync(new DateOnly(2026, 12, 27), 98601, 0, day: 1);
        await SessionAsync(new DateOnly(2026, 12, 27), 98601, 0, day: 5);

        var report = await GetAsync(Super, Subjects + "?search=WK-1&from=2026-12-28&to=2027-01-05");

        Assert.That(Only(report, "class", "week", "heldOn"), Is.EqualTo((string[])["WK-1|28 Dec to 3 Jan 2027|2027-01-01"]));
    }

    [Test]
    public async Task TC_REP_R54_02_and_R55_02_a_class_held_today_is_the_last_session_but_in_no_period_yet()
    {
        await SessionAsync(new DateOnly(2026, 12, 13), 98601, 0, day: 3);

        var sessions = await GetAsync(Super, Sessions + "?search=WK-1&from=2026-12-01&to=2026-12-31");
        var subjects = await GetAsync(Super, Subjects + "?search=WK-1&from=2026-12-01&to=2026-12-31");
        var old = await GetAsync(Super, "/reports/subject-conduction?gender=1&from=12-2026&to=12-2026&classId=98601");

        Assert.That(Only(sessions, "class", "sessions", "period", "lastOn")[^1], Is.EqualTo("WK-1|10|1|2026-12-16"));
        // The old report counts today.
        Assert.That(Only(subjects, "class", "heldOn")[^1], Is.EqualTo("WK-1|2026-12-07"));
        Assert.That(OldWeek(old["rows"]!.AsArray()[^1]), Does.StartWith("WK-1|MIQDAD|Wk Teacher Alif|2026-12-16"));
    }

    // ---- Active teachers ----

    [Test]
    public Task TC_REP_R56_01_every_reader_and_gender_gets_the_teachers_order_and_classes_of_the_old_report() =>
        CompareAsync(async (reader, gender) => (
            Old((await GetAsync(reader, $"/reports/active-teachers?gender={gender}"))["teachers"], OldTeacherFields),
            Only(await GetAsync(reader, $"{Teachers}?gender={gender}"), "teacher", "level", "classes", "teaches", "attends", "taughtBy")));

    [Test]
    public async Task TC_REP_R56_02_each_teacher_once_by_their_own_gender_as_written()
    {
        var report = await GetAsync(Super, Teachers);

        Assert.That(report["filters"]!.AsObject().ContainsKey("period"), Is.False);
        // The teacher of WK-6, a ladies member in a gents class, is not listed, nor is the class Ba has left.
        Assert.That(Lines(report), Is.EqualTo((string[])
        [
            "Wk Teacher Alif|SALMAN|3|WK-3, WK-1, WK-5|WK-2|Wk Teacher Ba", "Wk Teacher Ba|SALMAN|3|WK-11, WK-2, WK-4|WK-1|Wk Teacher Alif",
        ]));
        Assert.That(report.ToJsonString(), Does.Not.Contain("92911"), "a member number");
        Assert.That(Lines(await GetAsync(Super, Teachers + "?gender=2")), Is.EqualTo((string[])["Wk Teacher Lady|MIQDAD|1|WK-L-8||"]));
    }

    [TestCase("level=ABUZAR", "Wk Teacher Ba|3")]
    [TestCase("level=SALMAN&city=Solo", "Wk Teacher Ba|3")]
    [TestCase("city=Else&level=SALMAN", "Wk Teacher Alif|3")]
    [TestCase("search=wk-5", "Wk Teacher Alif|3")]
    [TestCase("search=teacher ba", "Wk Teacher Ba|3")]
    public async Task TC_REP_R56_03_a_filter_keeps_a_teacher_one_of_whose_classes_it_matches(string filter, string expected)
    {
        Assert.That(Only(await GetAsync(Super, Teachers + "?" + filter), "teacher", "classes"), Is.EqualTo((string[])[expected]));
    }

    [Test]
    public async Task TC_REP_R56_02_a_number_two_accounts_hold_counts_no_class_twice()
    {
        var before = (Lines(await GetAsync(Super, Sessions)), Lines(await GetAsync(Super, Subjects)), Lines(await GetAsync(Super, Teachers)));
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email) select token, 'second.' || token || '@example.invalid' from identity.users where token in (929111, 929112); "
            + "insert into membership.member_profiles (user_id, name, gender) select u.id, first.name, first.gender from identity.users u "
            + "join identity.users one on one.token = u.token and one.id <> u.id join membership.member_profiles first on first.user_id = one.id where u.email like 'second.%'");

        Assert.That(Lines(await GetAsync(Super, Sessions)), Is.EqualTo(before.Item1));
        Assert.That(Lines(await GetAsync(Super, Subjects)), Is.EqualTo(before.Item2));
        Assert.That(Lines(await GetAsync(Super, Teachers)), Is.EqualTo(before.Item3));
    }

    // ---- Access and files ----

    [Test]
    public async Task TC_REP_R14_05_only_a_reader_gets_it_and_only_the_classes_they_may_see()
    {
        foreach (var route in new[] { Sessions, Subjects, Teachers })
        {
            Assert.That((await kit.SendAsync(Plain, HttpMethod.Get, route)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
            var narrow = string.Join('\n', Lines(await GetAsync(Narrow, route)));
            Assert.That(narrow, Does.Contain("WK-2").And.Not.Contain("WK-3").And.Not.Contain("WK-4"), route);
            Assert.That((await kit.SendAsync(Super, HttpMethod.Post, route + "/rows/98601/message")).Status, Is.Not.EqualTo(HttpStatusCode.OK));
        }

        Assert.That((await kit.SendAsync(Narrow, HttpMethod.Get, Sessions + "/rows/98604?figure=period")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task TC_REP_R8_05_both_files_hold_the_screens_rows()
    {
        foreach (var route in new[] { Sessions, Subjects, Teachers })
        {
            var lines = Lines(await GetAsync(Super, route + "?search=WK-1"));
            var file = await kit.DownloadAsync(Super, route + "/download?format=xlsx&search=WK-1");
            var cells = string.Join('\n', file.Cells());

            Assert.That(lines, Is.Not.Empty);
            Assert.That(lines.SelectMany(l => l.Split('|')).Where(c => !cells.Contains(c, StringComparison.Ordinal)), Is.Empty, route);
            Assert.That((await kit.DownloadAsync(Super, route + "/download?format=pdf&search=WK-1")).Status, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(renderer.Html, Does.Contain("Wk Teacher Alif"));
        }
    }

    private sealed class FakeRenderer : IPdfRenderer
    {
        public string? Html { get; private set; }

        public Task<Result<byte[]>> RenderAsync(string html, CancellationToken ct)
        {
            Html = html;
            return Task.FromResult(Result.Ok(Encoding.ASCII.GetBytes("%PDF-fake")));
        }
    }
}
