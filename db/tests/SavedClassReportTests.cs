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
/// Class summary and Conduction as saved reports (issue 504, step 3b), through the API as the limited role on <see cref="SavedWeeklyWorld"/>: the classes, order and numbers of the reports they replace,
/// and a written table, because equality alone passes when shared code is wrong.
/// </summary>
public sealed class SavedClassReportTests
{
    private const string Today = "2026-12-16";
    private const string Summary = "/saved-reports/class-summary";
    private const string Conduction = "/saved-reports/conduction";

    private const string Weekly = "/saved-reports/weekly";

    // Narrow holds reports:read for everyone but only its assigned classes: the old two show it every class, a saved report never does.
    private static readonly int[] SameAsOld = [.. Readers.Where(r => r != Narrow)];

    private static readonly string[] SummaryCounts = ["expected", "conducted", "notFilled", "notConducted"];
    private static readonly string[] ConductionFields = ["class", "level", "teacher", "expected", "conducted", "notConducted", "notFilled", "percentConduction", "percentAttendance"];
    private static readonly string[] Subjects = ["arabic", "aqaed", "ahkam", "akhlaq", "other"];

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

    [SetUp]
    public async Task SetUpAsync()
    {
        clock.Now = At(Today);
        await SeedAsync(Today);
        await TestDatabase.ExecuteAsync(
            "update classes.class_sessions set duration = 40 where class_id = 98601 and conducted = 1; "
            + "update classes.class_sessions set arabic_topic = 'Verbs' where class_id = 98601 and arabic_conducted = 'Y'; "
            + "update classes.class_sessions s set attendance = (select count(*) from classes.class_attendance a where a.session_id = s.id and a.present = 1) where s.conducted = 1");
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

    private static List<string> Lines(JsonNode report) =>
        [.. report["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Text)))];

    private static List<string> Codes(JsonNode report) => [.. report["rows"]!.AsArray().Select(r => Text(r!["cells"]![0]))];

    private static List<string> Rows(JsonNode detail) => [.. detail["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Text)))];

    private static string Period(JsonNode report) => Text(report["filters"]!["period"]!["from"]) + " " + Text(report["filters"]!["period"]!["to"]);

    /// <summary>The cells of these columns only, by key.</summary>
    private static List<string> Only(JsonNode report, params string[] keys)
    {
        var at = report["columns"]!.AsArray().Select((c, i) => (Key: Text(c!["key"]), i)).ToDictionary(c => c.Key, c => c.i);
        return [.. report["rows"]!.AsArray().Select(r => string.Join('|', keys.Select(k => Text(r!["cells"]![at[k]]))))];
    }

    // ---- Class summary ----

    private static string OldSummaryLine(JsonNode? c)
    {
        var subjects = Subjects.Select(s => c!["subjects"] is { } taught ? Text(taught[s]!["count"]) : "0");
        string[] first = [Text(c!["class"]), Text(c["level"]), Text(c["teacher"])];
        string[] last = [Text(c["percentConduction"]), Text(c["percentAttendance"]), Text(c["avgStudents"]), Text(c["avgDuration"])];
        return string.Join('|', first.Concat(SummaryCounts.Select(k => Text(c[k]))).Concat(last).Concat(subjects));
    }

    private static List<string> NewSummary(JsonNode report) => Only(
        report, ["class", "level", "teacher", "expected", "held", "notFilled", "notHeld", "heldOfExpected", "attendance", "students", "minutes", .. Subjects]);

    [TestCase("11-2026", "11-2026")]
    [TestCase("10-2026", "11-2026")]
    [TestCase("01-2026", "11-2026")]
    public async Task TC_REP_R51_01_every_reader_and_gender_gets_the_classes_order_and_numbers_of_the_old_report(string fromMonth, string toMonth)
    {
        var compared = 0;
        foreach (var reader in SameAsOld)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var old = await GetAsync(reader, $"/reports/summary?gender={gender}&from={fromMonth}&to={toMonth}");
                var report = await GetAsync(reader, $"{Summary}?gender={gender}&from={Text(old["periodFrom"])}&to={Text(old["periodTo"])}");
                var lines = old["classes"]!.AsArray().Select(OldSummaryLine).ToList();

                Assert.That(NewSummary(report), Is.EqualTo(lines), $"reader {reader}, gender {gender}");
                compared += lines.Count;
            }
        }

        Assert.That(compared, Is.GreaterThan(5));
    }

    [Test]
    public async Task TC_REP_R51_01_and_04_without_dates_it_gives_the_last_28_days_as_written()
    {
        var report = await GetAsync(Super, Summary);

        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-18","to":"2026-12-15","canChange":true}"""));
        // Expected, forms filled, held, not held, not filled, held of expected, held of forms filled, attendance, average students and minutes, then the subjects.
        Assert.That(Lines(report), Is.EqualTo((string[])
        [
            "WK-11|SALMAN|Wk Teacher Ba|4|4|4|0|0|100|100|50|1|0|4|4|4|4|0",
            "WK-2|ABUZAR|Wk Teacher Ba|4|2|2|0|2|50|100|0|0|0|2|2|2|2|0",
            "WK-1|MIQDAD|Wk Teacher Alif|4|3|3|0|1|75|100|100|1|40|3|3|3|3|0",
            "WK-4|MIQDAD|Wk Teacher Ba|4|3|1|2|1|25|33|0|0|0|1|1|1|1|0",
        ]));
        Assert.That(report["rows"]!.AsArray().Select(r => r!.AsObject().ContainsKey("message")), Has.All.False);
    }

    [Test]
    public async Task TC_REP_R51_02_more_forms_than_expected_classes_leave_nothing_not_filled()
    {
        await SessionAsync(Sunday(Today), 98611, 0, day: 4);

        var report = await GetAsync(Super, Summary + "?search=WK-11");
        var behind = await GetAsync(Super, Summary + "/rows/98611?figure=notFilled");

        Assert.That(Only(report, "expected", "filled", "notFilled"), Is.EqualTo((string[])["4|5|0"]));
        Assert.That(Rows(behind), Is.Empty);
    }

    // ---- Conduction ----

    private static string OldConductionLine(JsonNode? c) => string.Join('|', ConductionFields.Select(k => Text(c![k])));

    [TestCase(2026, 47)]
    [TestCase(2026, 44)]
    [TestCase(2026, 5)]
    public async Task TC_REP_R52_01_every_reader_and_gender_gets_the_classes_order_and_numbers_of_the_old_report(int year, int week)
    {
        var compared = 0;
        foreach (var reader in SameAsOld)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var old = await GetAsync(reader, $"/reports/conduction?gender={gender}&year={year}&week={week}");
                var report = await GetAsync(reader, $"{Conduction}?gender={gender}&from={Text(old["periodFrom"])}&to={Text(old["periodTo"])}");
                var lines = old["classes"]!.AsArray().Select(OldConductionLine).ToList();

                Assert.That(Only(report, "class", "level", "teacher", "weeks", "held", "notHeld", "notFilled", "heldOfForms", "attendance"), Is.EqualTo(lines), $"reader {reader}, gender {gender}");
                Assert.That(Period(report), Is.EqualTo(Text(old["periodFrom"]) + " " + Text(old["periodTo"])));
                compared += lines.Count;
            }
        }

        Assert.That(compared, Is.GreaterThan(5));
    }

    [Test]
    public async Task TC_REP_R52_01_without_dates_it_gives_the_last_four_completed_weeks_as_written()
    {
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, status) select 98611, 910000 + g, 'A' from generate_series(1, 4) g");

        var report = await GetAsync(Super, Conduction);

        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-15","to":"2026-12-12","canChange":true}"""));
        // Weeks, held, not held, not filled, held of expected, held of forms filled, attendance. WK-11 met twice in one week: 3 present over 5 classes, of 4 students.
        Assert.That(Lines(report), Is.EquivalentTo((string[])
        [
            "WK-3|SALMAN|Wk Teacher Alif|4|1|3|0|25|25|0", "WK-11|SALMAN|Wk Teacher Ba|5|5|0|0|100|100|15", "WK-2|ABUZAR|Wk Teacher Ba|4|3|0|1|75|100|0",
            "WK-1|MIQDAD|Wk Teacher Alif|4|4|0|0|100|100|0", "WK-4|MIQDAD|Wk Teacher Ba|4|2|2|0|50|50|0", "WK-5|MIQDAD|Wk Teacher Alif|4|4|0|0|100|100|0",
            "WK-6|BILAL|Wk Teacher Alif|4|4|0|0|100|100|0",
        ]));
    }

    [TestCase("2026-12-02", "2026-12-02", "2026-11-29 2026-12-05")]
    [TestCase("2026-12-29", "2027-01-05", "2026-12-27 2027-01-09")]
    [TestCase("0001-01-01", "0001-01-02", "0001-01-01 0001-01-06")]
    public async Task TC_REP_R52_02_chosen_days_are_widened_to_their_weeks(string from, string to, string weeks)
    {
        clock.Now = At("2027-01-20");

        var report = await GetAsync(Super, $"{Conduction}?from={from}&to={to}");

        Assert.That(Period(report), Is.EqualTo(weeks));
    }

    [Test]
    public async Task TC_REP_R52_04_the_week_across_New_Year_is_one_week()
    {
        clock.Now = At("2027-01-27");
        await SeedAsync("2027-01-27");
        await TestDatabase.ExecuteAsync("delete from classes.class_sessions where class_id = 98601");
        // Sunday 27 December: the week's one class, held.
        await SessionAsync(Sunday("2027-01-27"), 98601, 3);

        var report = await GetAsync(Super, Conduction + "?search=WK-1&from=2026-12-27&to=2027-01-09");
        var behind = await GetAsync(Super, Conduction + "/rows/98601?figure=notFilled&from=2026-12-27&to=2027-01-09");

        Assert.That(Only(report, "class", "weeks", "held", "notHeld", "notFilled"), Does.Contain("WK-1|2|1|0|1"));
        Assert.That(Rows(behind), Is.EqualTo((string[])["2027-01-03|2027-01-09"]));
    }

    [Test]
    public async Task TC_REP_R53_01_each_share_says_what_it_is_a_share_of()
    {
        // Ten Mondays, 16 Nov 2026 to 18 Jan 2027: six held, four without a form.
        clock.Now = At("2027-01-27");
        await SeedAsync("2027-01-27");
        await TestDatabase.ExecuteAsync("delete from classes.class_sessions where class_id = 98601");
        for (var week = 0; week < 6; week++)
        {
            await SessionAsync(Sunday("2027-01-27"), 98601, week);
        }

        var report = await GetAsync(Super, Summary + "?search=WK-1&from=2026-11-15&to=2027-01-23");

        Assert.That(Only(report, "class", "expected", "held", "notFilled", "heldOfExpected", "heldOfForms")[^1], Is.EqualTo("WK-1|10|6|4|60|100"));
        var labels = report["columns"]!.AsArray().Select(c => Text(c!["label"])).ToList();
        Assert.That(labels, Does.Contain("Held, of expected").And.Contain("Held, of forms filled"));
    }

    // ---- The Weekly report ----

    private static string OldWeek(JsonNode? week) => Text(week!["status"]) switch
    {
        "held" => Text(week["sessions"]),
        "notHeld" => "0",
        _ => string.Empty,
    };

    private static string OldWeeklyLine(JsonNode? c) => string.Join('|', new[] { Text(c!["class"]), Text(c["level"]), Text(c["teacher"]) }.Concat(c["weeks"]!.AsArray().Select(OldWeek)));

    private static List<string> WeeksOf(JsonNode report) =>
        [.. report["columns"]!.AsArray().Where(c => Text(c!["kind"]) == "week").Select(c => Text(c!["from"]) + " " + Text(c["to"]))];

    [TestCase("11-2026", "11-2026")]
    [TestCase("12-2026", "12-2026")]
    [TestCase("01-2026", "11-2026")]
    public async Task TC_REP_R57_01_every_reader_and_gender_gets_the_classes_order_and_weeks_of_the_old_report(string fromMonth, string toMonth)
    {
        var compared = 0;
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var old = await GetAsync(reader, $"/reports/weekly?gender={gender}&from={fromMonth}&to={toMonth}");
                var weeks = old["weeks"]!.AsArray();
                var report = await GetAsync(reader, $"{Weekly}?gender={gender}&from={Text(weeks[0]!["from"])}&to={Text(weeks[^1]!["from"])}");
                var lines = old["classes"]!.AsArray().Select(OldWeeklyLine).ToList();

                Assert.That(Lines(report), Is.EqualTo(lines), $"reader {reader}, gender {gender}");
                Assert.That(WeeksOf(report), Is.EqualTo(weeks.Select(w => Text(w!["from"]) + " " + Text(w["to"]))));
                compared += lines.Count;
            }
        }

        Assert.That(compared, Is.GreaterThan(5));
    }

    [Test]
    public async Task TC_REP_R57_01_and_02_without_dates_it_gives_the_last_four_completed_weeks_as_written()
    {
        var report = await GetAsync(Super, Weekly);

        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-15","to":"2026-12-12","canChange":true}"""));
        Assert.That(report["columns"]![3]!.ToJsonString(), Is.EqualTo("""{"key":"2026-11-15","label":"15 Nov to 21 Nov 2026","kind":"week","rule":null,"opens":false,"from":"2026-11-15","to":"2026-11-21"}"""));
        Assert.That(report["columns"]![0]!.AsObject().ContainsKey("from"), Is.False);
        // How many times the class was held in the week; 0 is not held, nothing is no form. A class without a teacher has no weeks, as in the old report.
        Assert.That(Lines(report), Is.EqualTo((string[])
        [
            "WK-3|SALMAN|Wk Teacher Alif|1|0|0|0", "WK-11|SALMAN|Wk Teacher Ba|1|1|1|2", "WK-2|ABUZAR|Wk Teacher Ba|1|1|1|", "WK-1|MIQDAD|Wk Teacher Alif|1|1|1|1",
            "WK-4|MIQDAD|Wk Teacher Ba|1|1|0|0", "WK-5|MIQDAD|Wk Teacher Alif|1|1|1|1", "WK-7|MIQDAD|||||", "WK-6|BILAL|Wk Teacher Alif|1|1|1|1",
        ]));
    }

    [Test]
    public async Task TC_REP_R57_02_the_file_says_each_week_in_words()
    {
        var file = await kit.DownloadAsync(Super, Weekly + "/download?format=xlsx");

        var cells = string.Join('\n', file.Cells());
        Assert.That(cells, Does.Contain("15 Nov to 21 Nov 2026"));
        foreach (var word in new[] { "Conducted", "Conducted (2)", "Not Conducted", "Not filled" })
        {
            Assert.That(cells.Split('\n'), Has.Some.EndsWith(word));
        }

        Assert.That((await kit.DownloadAsync(Super, Weekly + "/download?format=pdf")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(renderer.Html, Does.Contain("Not Conducted"));
    }

    [Test]
    public async Task TC_REP_R57_03_chosen_days_give_a_column_for_each_whole_week_also_across_New_Year()
    {
        clock.Now = At("2027-01-20");

        var report = await GetAsync(Super, Weekly + "?from=2026-12-29&to=2027-01-05");

        Assert.That(WeeksOf(report), Is.EqualTo((string[])["2026-12-27 2027-01-02", "2027-01-03 2027-01-09"]));
        Assert.That(Text(report["columns"]![3]!["label"]), Is.EqualTo("27 Dec to 2 Jan 2027"));
    }

    [Test]
    public async Task TC_REP_R57_04_no_week_opens_rows()
    {
        Assert.That((await kit.SendAsync(Super, HttpMethod.Get, Weekly + "/rows/98601?figure=2026-11-15")).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    // ---- Behind the figures, access, filters and files ----

    [Test]
    public async Task TC_REP_R51_03_and_R52_03_every_figure_that_opens_lists_as_many_rows_as_it_says()
    {
        var opened = 0;
        foreach (var route in new[] { Summary, Conduction })
        {
            var report = await GetAsync(Super, route);
            var columns = report["columns"]!.AsArray();
            foreach (var row in report["rows"]!.AsArray())
            {
                for (var i = 0; i < columns.Count; i++)
                {
                    if (Text(columns[i]!["opens"]) != "true" || Text(columns[i]!["kind"]) == "percent")
                    {
                        continue;
                    }

                    var behind = await GetAsync(Super, $"{route}/rows/{Text(row!["id"])}?figure={Text(columns[i]!["key"])}");
                    opened++;
                    Assert.That(behind["rows"]!.AsArray(), Has.Count.EqualTo(row["cells"]![i]!.GetValue<int>()), $"{route}, {Text(row["cells"]![0])}, {Text(columns[i]!["key"])}");
                }
            }
        }

        Assert.That(opened, Is.GreaterThan(40));
    }

    [Test]
    public async Task TC_REP_R51_03_the_rows_say_when_how_long_who_came_why_not_and_what_was_taught()
    {
        Assert.That(Rows(await GetAsync(Super, Summary + "/rows/98601?figure=held"))[0], Is.EqualTo("2026-12-07|40|3|3"));
        Assert.That(Rows(await GetAsync(Super, Summary + "/rows/98604?figure=notHeld")), Is.EqualTo((string[])["2026-12-07|Holiday", "2026-11-30|Holiday"]));
        Assert.That(Rows(await GetAsync(Super, Summary + "/rows/98602?figure=notFilled")), Is.EqualTo((string[])["2026-12-07", "2026-12-14"]));
        Assert.That(Rows(await GetAsync(Super, Summary + "/rows/98601?figure=arabic"))[0], Is.EqualTo("2026-12-07|Verbs"));
        Assert.That(Rows(await GetAsync(Super, Conduction + "/rows/98604?figure=notHeld"))[0], Is.EqualTo("2026-11-29|2026-12-05|2026-11-30|Holiday"));
        Assert.That(Rows(await GetAsync(Super, Conduction + "/rows/98602?figure=notFilled")), Is.EqualTo((string[])["2026-12-06|2026-12-12"]));
    }

    [Test]
    public async Task TC_REP_R51_05_and_R57_04_only_a_reader_gets_it_and_only_the_classes_they_may_see()
    {
        foreach (var route in new[] { Summary, Conduction, Weekly })
        {
            Assert.That((await kit.SendAsync(Plain, HttpMethod.Get, route)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
            Assert.That(Codes(await GetAsync(Narrow, route)), Is.SupersetOf((string[])["WK-1", "WK-2", "WK-11"]).And.Not.Contain("WK-4"));
            // The Weekly report has no figure that opens, and lists the class without a teacher (WK-7) as the old one does.
            var refused = route == Weekly ? HttpStatusCode.UnprocessableEntity : HttpStatusCode.NotFound;
            Assert.That((await kit.SendAsync(Narrow, HttpMethod.Get, route + "/rows/98604?figure=held")).Status, Is.EqualTo(refused));
            Assert.That(Codes(await GetAsync(Super, route + "?city=Else&level=MIQDAD")), Is.EqualTo(route == Weekly ? ["WK-4", "WK-7"] : (string[])["WK-4"]), route);
            Assert.That((await kit.SendAsync(Super, HttpMethod.Get, route + "?from=2024-01-01&to=2026-01-01")).Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
            Assert.That((await kit.SendAsync(Super, HttpMethod.Post, route + "/rows/98601/message")).Status, Is.Not.EqualTo(HttpStatusCode.OK));
        }
    }

    [Test]
    public async Task TC_REP_R51_05_both_files_hold_the_screens_classes_and_figures()
    {
        foreach (var route in new[] { Summary, Conduction })
        {
            var screen = await GetAsync(Super, route + "?level=MIQDAD");
            var file = await kit.DownloadAsync(Super, route + "/download?format=xlsx&level=MIQDAD");
            var pdf = await kit.DownloadAsync(Super, route + "/download?format=pdf&level=MIQDAD");

            var cells = string.Join('\n', file.Cells());
            Assert.That(cells, Does.Contain("Held, of expected").And.Contain("Period: " + Period(screen).Replace(" ", " to ", StringComparison.Ordinal)));
            Assert.That(Codes(screen), Is.Not.Empty);
            Assert.That(Codes(screen).All(c => cells.Contains(c, StringComparison.Ordinal)), Is.True);
            Assert.That(cells, Does.Not.Contain("WK-11"));
            Assert.That(pdf.Status, Is.EqualTo(HttpStatusCode.OK), pdf.Text);
            Assert.That(renderer.Html, Does.Contain("Held, of forms filled"));
        }
    }

    [Test]
    public async Task TC_REP_R51_01_a_class_whose_teachers_number_two_accounts_hold_is_listed_once()
    {
        var before = (Lines(await GetAsync(Super, Summary)), Lines(await GetAsync(Super, Conduction)));
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email) select token, 'second.' || token || '@example.invalid' from identity.users where token in (929111, 929112); "
            + "insert into membership.member_profiles (user_id, name, gender) select u.id, first.name, first.gender from identity.users u "
            + "join identity.users one on one.token = u.token and one.id <> u.id join membership.member_profiles first on first.user_id = one.id where u.email like 'second.%'");

        Assert.That(Lines(await GetAsync(Super, Summary)), Is.EqualTo(before.Item1));
        Assert.That(Lines(await GetAsync(Super, Conduction)), Is.EqualTo(before.Item2));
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
