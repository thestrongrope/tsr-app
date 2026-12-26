using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Platform.Api.Domain;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The saved reports of the weekly class check (issue 458), through the API as the limited role on <see cref="SavedWeeklyWorld"/>: each gives the classes, order and numbers of the report it replaces
/// (compared with that report, and with a written table, because equality alone passes when shared code is wrong).
/// </summary>
public sealed partial class SavedWeeklyReportTests
{
    private const string Today = "2026-12-16";
    private const string ScopeNote = "Only the classes you may see";

    private static readonly string[] Six = ["forms-not-filled", "forms-late", "classes-not-held", "subjects-not-taught", "low-attendance", "pending-work"];

    private static readonly int[] Gents = [98603, 98611, 98602, 98601, 98604, 98605, 98607, 98606];
    private static readonly int[] Solo = [98611, 98602, 98601, 98605, 98606];
    private static readonly int[] Ladies = [98608];

    private readonly FakeRenderer renderer = new();
    private FixedClock clock = null!;
    private MembershipTestKit kit = null!;

    /// <summary>The classes a reader gets for a gender asked: a reader locked to one gender gets it whatever is asked.</summary>
    private static int[] Reach(int reader, int gender) => reader switch
    {
        Super => gender == 1 ? Gents : Ladies,
        GentsAdmin => Gents,
        LadiesAdmin => Ladies,
        Coordinator => Solo,
        BothCoordinator => gender == 1 ? Solo : Ladies,
        Narrow => gender == 1 ? Solo : [],
        _ => [],
    };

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
    }

    // ---- reading helpers ----

    private async Task<JsonNode> GetAsync(int caller, string url)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, url);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + reply.Body);
        return reply.Json!;
    }

    private static string Route(string key) => "/saved-reports/" + key;

    private static int Id(JsonNode? row) => row!["id"]!.GetValue<int>();

    private static int[] Ids(JsonNode report) => [.. report["rows"]!.AsArray().Select(Id)];

    private static string Text(JsonNode? node) => node switch
    {
        null => string.Empty,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => node.ToJsonString(),
    };

    private static string Line(JsonNode? row, int from = 3) => Id(row) + "|" + string.Join('|', row!["cells"]!.AsArray().Skip(from).Select(Text));

    private static List<string> Lines(JsonNode report) => [.. report["rows"]!.AsArray().Select(r => Line(r))];

    private static List<string> Rows(JsonNode detail) => [.. detail["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Text)))];

    private static string Only(IEnumerable<(int Id, string Line)> table, int[] reach) =>
        string.Join('\n', reach.SelectMany(id => table.Where(t => t.Id == id)).Select(t => t.Line));

    // ---- TC-REP-R42-01: the four lists of the week are This Week's ----

    private static readonly (int Id, string Line)[] NotFilled = [(98602, "98602|Form not submitted"), (98607, "98607|Form not submitted")];
    private static readonly (int Id, string Line)[] NotHeld = [(98603, "98603|No class for 3 weeks"), (98604, "98604|No class for 2 weeks"), (98608, "98608|No class for 4 weeks")];
    private static readonly (int Id, string Line)[] NotTaught = [(98605, "98605|Arabic: not taught for 3 weeks; Aqaed: not taught for 2 weeks")];
    private static readonly (int Id, string Line)[] Low = [(98606, "98606|Attendance 33%")];

    /// <summary>The list in its report's order, narrowed to what the reader reaches: not held is longest streak first, the others are in class order.</summary>
    private static string Expected((int Id, string Line)[] table, int[] reach) =>
        string.Join('\n', table.Where(t => reach.Contains(t.Id)).Select(t => t.Line));

    private static string Stage(JsonNode review, string stage, Func<JsonNode, bool> keep, Func<JsonNode, string> finding) =>
        string.Join('\n', review["stages"]![stage]!.AsArray().Where(r => keep(r!)).Select(r => r!["classId"]!.GetValue<int>() + "|" + finding(r!)));

    private static string Quiet(JsonNode row) => string.Join("; ", row["quiet"]!.AsArray().Select(q =>
    {
        var subject = Text(q!["subject"]);
        return $"{char.ToUpperInvariant(subject[0])}{subject[1..]}: not taught for {Text(q["weeks"])} weeks";
    }));

    [TestCase(Today, "2026-12-06", "2026-12-12")]
    [TestCase("2027-01-05", "2026-12-27", "2027-01-02")]
    [TestCase("2027-01-08", "2026-12-27", "2027-01-02")]
    public async Task TC_REP_R42_01_every_reader_and_gender_gets_the_lists_of_This_Week(string today, string from, string to)
    {
        clock.Now = At(today);
        await SeedAsync(today);
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var who = $"reader {reader}, gender {gender}";
                var reach = Reach(reader, gender);
                var review = await GetAsync(reader, "/reports/this-week?gender=" + gender);
                var expected = new (string Key, string Old, string Written)[]
                {
                    ("forms-not-filled", Stage(review, "cform", _ => true, r => Text(r["detail"])), Expected(NotFilled, reach)),
                    ("classes-not-held", Stage(review, "conduction", r => Text(r["detail"]).Length > 0, r => Text(r["detail"])), Expected(NotHeld, reach)),
                    ("subjects-not-taught", Stage(review, "conduction", r => r["quiet"]!.AsArray().Count > 0, Quiet), Expected(NotTaught, reach)),
                    ("low-attendance", Stage(review, "attendance", _ => true, r => Text(r["detail"])), Expected(Low, reach)),
                };
                foreach (var (key, old, written) in expected)
                {
                    var report = await GetAsync(reader, $"{Route(key)}?gender={gender}");
                    var lines = string.Join('\n', Lines(report));

                    Assert.That(lines, Is.EqualTo(old), key + ", " + who);
                    Assert.That(lines, Is.EqualTo(written), key + ", " + who);
                    Assert.That(Text(report["filters"]!["period"]!["from"]), Is.EqualTo(from), key);
                    Assert.That(Text(report["filters"]!["period"]!["to"]), Is.EqualTo(to), key);
                    Assert.That(Text(report["filters"]!["period"]!["canChange"]), Is.EqualTo("false"), key);
                }
            }
        }
    }

    // ---- TC-REP-R41-01: pending work is the pending report's ----

    private static readonly (int Id, string Line)[] Pending =
    [
        (98611, "98611|1|0|0|0"), (98602, "98602|2|0|0|1"), (98604, "98604|1|1|0|2"), (98601, "98601|1|1|1|2"), (98608, "98608|1|1|0|2"),
    ];

    private static readonly string[] OldFigures = ["classId", "notFilled", "mcqPending", "mcqConducted", "mcqExpected"];

    private static List<string> OldPending(JsonNode old) =>
        [.. old["teachers"]!.AsArray().SelectMany(t => t!["classes"]!.AsArray()).Select(c =>
            string.Join('|', OldFigures.Select(f => Text(c![f]))))];

    private static Dictionary<int, string> OldDates(JsonNode old) =>
        old["teachers"]!.AsArray().SelectMany(t => t!["classes"]!.AsArray()).ToDictionary(c => c!["classId"]!.GetValue<int>(), c => string.Join(',', c!["dates"]!.AsArray().Select(Text)));

    [Test]
    public async Task TC_REP_R41_01_every_reader_and_gender_gets_the_classes_numbers_and_dates_of_the_pending_report()
    {
        var periods = new (string Name, string? From, string? To)[]
        {
            ("default", null, null), ("a day", "2026-12-07", "2026-12-07"), ("a month", "2026-11-01", "2026-11-30"), ("366 days", "2025-12-10", "2026-12-10"), ("the future", "2027-02-01", "2027-02-10"),
        };
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                foreach (var (name, from, to) in periods)
                {
                    var who = $"reader {reader}, gender {gender}, {name}";
                    var old = await GetAsync(reader, $"/reports/pending?gender={gender}" + (from is null ? string.Empty : $"&fromDay={from}&toDay={to}"));
                    var asked = from is null ? string.Empty : $"&from={from}&to={to}";
                    var report = await GetAsync(reader, $"{Route("pending-work")}?gender={gender}{asked}");

                    Assert.That(Lines(report), Is.EqualTo(OldPending(old)), who);
                    Assert.That(Text(report["filters"]!["period"]!["from"]), Is.EqualTo(Text(old["periodFrom"])), who);
                    Assert.That(Text(report["filters"]!["period"]!["to"]), Is.EqualTo(Text(old["periodTo"])), who);
                    foreach (var (id, dates) in OldDates(old))
                    {
                        var behind = await GetAsync(reader, $"{Route("pending-work")}/rows/{id}?figure=notFilled&gender={gender}{asked}");
                        Assert.That(string.Join(',', Rows(behind)), Is.EqualTo(dates), who + ", class " + id);
                    }
                }

                var written = await GetAsync(reader, $"{Route("pending-work")}?gender={gender}");
                var reach = Reach(reader, gender);
                // Teacher by teacher, the teacher with most forms first: the order of the written table.
                Assert.That(string.Join('\n', Lines(written)), Is.EqualTo(Expected(Pending, reach)), $"reader {reader}, gender {gender}");
            }
        }
    }

    [Test]
    public async Task TC_REP_R41_01_one_level_gives_the_pending_reports_classes_of_that_level()
    {
        var old = await GetAsync(Super, "/reports/pending?gender=1&level=MIQDAD");
        var report = await GetAsync(Super, Route("pending-work") + "?gender=1&level=MIQDAD");

        Assert.That(Lines(report), Is.EqualTo(OldPending(old)));
        Assert.That(Ids(report), Is.EqualTo((int[])[98604, 98601]));
    }

    // ---- TC-REP-R43: forms filled late ----

    [Test]
    public async Task TC_REP_R43_04_every_reader_and_gender_gets_the_classes_with_late_forms_most_first()
    {
        (int Id, string Line)[] late = [(98611, "98611|2"), (98606, "98606|1")];
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var report = await GetAsync(reader, $"{Route("forms-late")}?gender={gender}");

                Assert.That(string.Join('\n', Lines(report)), Is.EqualTo(Expected(late, Reach(reader, gender))), $"reader {reader}, gender {gender}");
            }
        }

        var week = Sunday(Today);
        var behind = await GetAsync(Super, Route("forms-late") + "/rows/98611?figure=late");
        Assert.That(Rows(behind), Is.EqualTo((string[])
        [
            $"{Iso(week.AddDays(-13))}|{Iso(week.AddDays(-8))}|5", $"{Iso(week.AddDays(-6))}|{Iso(week.AddDays(-2))}|4",
        ]));
    }

    [Test]
    public async Task TC_REP_R43_03_edits_classes_not_held_deleted_forms_and_two_on_one_date_count_as_they_should()
    {
        await TestDatabase.ExecuteAsync("truncate classes.class_attendance, classes.class_sessions restart identity cascade");
        var week = Sunday(Today);
        // 98601: filled on time, edited long after. 98602: not held, filled 6 days after. 98603: filled late and deleted. 98604: two forms of one date, the first in time.
        await SessionAsync(week, 98601, 1);
        await TestDatabase.ExecuteAsync("update classes.class_sessions set updated_at = created_at + interval '20 days' where class_id = 98601");
        await SessionAsync(week, 98602, 1, held: false, filledAfter: 6);
        await SessionAsync(week, 98603, 1, filledAfter: 6);
        await TestDatabase.ExecuteAsync("update classes.class_sessions set deleted_at = now() where class_id = 98603");
        await SessionAsync(week, 98604, 1, filledAfter: 8);
        await SessionAsync(week, 98604, 1);
        await SessionAsync(week, 98605, 1, filledAfter: 7);
        await SessionAsync(week, 98605, 1, filledAfter: 5);

        var report = await GetAsync(Super, Route("forms-late"));

        Assert.That(Lines(report), Is.EqualTo((string[])["98602|1", "98605|1"]));
        var behind = await GetAsync(Super, Route("forms-late") + "/rows/98605?figure=late");
        Assert.That(Rows(behind).Single(), Does.EndWith("|5"), "the earliest filling of the date");
    }

    // ---- TC-REP-R4 and R10: dates ----

    [Test]
    public async Task TC_REP_R4_01_without_dates_the_period_moves_with_the_day()
    {
        var first = await GetAsync(Super, Route("forms-late"));
        clock.Now = At("2026-12-23");
        var later = await GetAsync(Super, Route("forms-late"));

        Assert.That(first["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-18","to":"2026-12-15","canChange":true}"""));
        Assert.That(later["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-25","to":"2026-12-22","canChange":true}"""));
    }

    [Test]
    public async Task TC_REP_R10_03_the_answer_and_both_files_state_the_period_in_force()
    {
        const string Asked = "?from=2026-12-01&to=2026-12-31";
        var screen = await GetAsync(Super, Route("forms-late") + Asked);
        var file = await kit.DownloadAsync(Super, Route("forms-late") + "/download" + Asked + "&format=xlsx");
        var pdf = await kit.DownloadAsync(Super, Route("forms-late") + "/download" + Asked + "&format=pdf");

        // An end after yesterday becomes yesterday.
        Assert.That(screen["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-12-01","to":"2026-12-15","canChange":true}"""));
        Assert.That(string.Join('\n', file.Cells()), Does.Contain("Period: 2026-12-01 to 2026-12-15"));
        Assert.That(pdf.Status, Is.EqualTo(HttpStatusCode.OK), pdf.Text);
        Assert.That(renderer.Html, Does.Contain("Period: 2026-12-01 to 2026-12-15"));
        Assert.That((await GetAsync(Super, Route("mcq-adherence")))["filters"]!.AsObject().ContainsKey("period"), Is.False);
    }

    // ---- TC-REP-R45: country and city ----

    [Test]
    public async Task TC_REP_R45_01_the_places_are_those_of_the_readers_classes_once_each_and_never_blank()
    {
        await TestDatabase.ExecuteAsync(
            "update classes.classes set city = case id when 98603 then ' mumbai ' when 98611 then 'Mumbai' when 98602 then '  ' else city end; "
            + "update classes.classes set country = case id when 98611 then ' india ' when 98601 then '' else country end; "
            + "update classes.classes set country = 'Elsewhere' where city = 'Else'");

        var all = await GetAsync(Super, Route("forms-not-filled"));
        var own = await GetAsync(Coordinator, Route("forms-not-filled"));

        Assert.That(all["filters"]!["city"]!.ToJsonString(), Is.EqualTo("""{"value":null,"choices":["mumbai","Solo","Else"]}"""));
        Assert.That(all["filters"]!["country"]!.ToJsonString(), Is.EqualTo("""{"value":null,"choices":["India","Elsewhere"]}"""));
        Assert.That(own["filters"]!["country"]!.ToJsonString(), Is.EqualTo("""{"value":null,"choices":["India"]}"""));
        Assert.That(own["filters"]!["city"]!.ToJsonString(), Is.EqualTo("""{"value":null,"choices":["Solo"]}"""));
    }

    [Test]
    public async Task TC_REP_R45_02_country_city_and_level_narrow_together_and_the_file_agrees()
    {
        await TestDatabase.ExecuteAsync("update classes.classes set country = 'Elsewhere' where id = 98607");
        const string Asked = "?country=%20india%20&city=ELSE&level=miqdad";
        var screen = await GetAsync(Super, Route("forms-not-filled").Replace("forms-not-filled", "classes-not-held", StringComparison.Ordinal) + Asked);
        var file = await kit.DownloadAsync(Super, Route("classes-not-held") + "/download" + Asked + "&format=xlsx");

        Assert.That(Ids(screen), Is.EqualTo((int[])[98604]));
        Assert.That(Text(screen["filters"]!["country"]!["value"]), Is.EqualTo("India"));
        Assert.That(Text(screen["filters"]!["city"]!["value"]), Is.EqualTo("Else"));
        Assert.That(string.Join('\n', file.Cells()), Does.Contain("Country: India. City: Else").And.Contain("WK-4").And.Not.Contain("WK-3"));
        Assert.That(Ids(await GetAsync(Super, Route("forms-not-filled") + "?country=Elsewhere")), Is.EqualTo((int[])[98607]));

        foreach (var (query, detail) in new[] { ("country=Nowhere", "Unknown country"), ("city=Nowhere", "Unknown city"), ("country=Nowhere&city=Nowhere", "Unknown country") })
        {
            var reply = await kit.SendAsync(Super, HttpMethod.Get, Route("forms-not-filled") + "?" + query);
            Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, detail)), query);
        }
    }

    [Test]
    public async Task TC_REP_R45_02_the_city_alone_narrows_the_classes_however_it_is_spelled()
    {
        await TestDatabase.ExecuteAsync("update classes.classes set city = ' Else ' where id = 98607");

        Assert.That(Ids(await GetAsync(Super, Route("forms-not-filled"))), Is.EquivalentTo((int[])[98602, 98607]));
        Assert.That(Ids(await GetAsync(Super, Route("forms-not-filled") + "?city=else")), Is.EqualTo((int[])[98607]));
        Assert.That(Ids(await GetAsync(Super, Route("forms-not-filled") + "?city=Solo")), Is.EqualTo((int[])[98602]));
    }

    [Test]
    public async Task TC_REP_R45_01_the_levels_offered_are_those_of_the_readers_classes_in_level_order()
    {
        foreach (var key in Six)
        {
            var gents = await GetAsync(Super, Route(key));
            var ladies = await GetAsync(LadiesAdmin, Route(key));

            Assert.That(gents["filters"]!["level"]!["choices"]!.ToJsonString(), Is.EqualTo("""["SALMAN","ABUZAR","MIQDAD","BILAL"]"""), key);
            Assert.That(ladies["filters"]!["level"]!["choices"]!.ToJsonString(), Is.EqualTo("""["MIQDAD"]"""), key);
        }
    }

    /// <summary>Two accounts can hold one number (identity.users.token is not unique), and the class then joins its teacher twice.</summary>
    [Test]
    public async Task TC_REP_R41_01_and_R42_01_a_class_whose_teachers_number_two_accounts_hold_is_listed_once()
    {
        async Task<Dictionary<string, string>> AnswersAsync()
        {
            var answers = new Dictionary<string, string>();
            foreach (var key in Six.Append("mcq-adherence"))
            {
                answers[key] = string.Join('\n', (await GetAsync(Super, Route(key)))["rows"]!.AsArray().Select(r => Id(r) + "|" + r!["cells"]!.ToJsonString()));
            }

            return answers;
        }

        var before = await AnswersAsync();
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email) select token, 'second.' || token || '@example.invalid' from identity.users where token in (929111, 929112); "
            + "insert into membership.member_profiles (user_id, name, gender) select u.id, first.name, first.gender from identity.users u "
            + "join identity.users one on one.token = u.token and one.id <> u.id join membership.member_profiles first on first.user_id = one.id where u.email like 'second.%'");

        Assert.That((await kit.SendAsync(Super, HttpMethod.Get, "/reports/this-week")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await AnswersAsync(), Is.EqualTo(before));
        var buttons = (await GetAsync(Super, Route("forms-not-filled")))["rows"]!.AsArray().Where(r => Id(r) == 98602).Select(r => r!["message"]!["canOpen"]!.GetValue<bool>());
        Assert.That(buttons, Is.EqualTo((bool[])[false]));
    }

    [Test]
    public async Task TC_REP_R43_02_the_day_a_form_was_filled_is_that_of_the_oldest_schedule_slot_that_is_not_deleted()
    {
        // 98601: three days after at 20:00 UTC is the fourth day in Kolkata. 98602: four days after at 02:00 UTC is still the third day in New York.
        await TestDatabase.ExecuteAsync(
            "update classes.class_schedules set timezone = 'America/New_York', deleted_at = now() where class_id = 98601; "
            + "insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) values (98601, 1, 18, 0, 'Asia/Kolkata', 929101); "
            + "insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) values (98601, 2, 18, 0, 'America/New_York', 929101); "
            + "update classes.class_schedules set timezone = 'America/New_York' where class_id = 98602; "
            + "update classes.class_sessions set created_at = (conducted_on + 3) + time '20:00' at time zone 'UTC' where class_id = 98601; "
            + "update classes.class_sessions set created_at = (conducted_on + 4) + time '02:00' at time zone 'UTC' where class_id = 98602");

        var listed = Ids(await GetAsync(Super, Route("forms-late")));

        Assert.That(listed, Does.Contain(98601));
        Assert.That(listed, Does.Not.Contain(98602));
    }

    [Test]
    public async Task TC_REP_R48_01_a_reader_of_assigned_classes_granted_all_reports_cannot_open_another_class()
    {
        const string Rows = "/rows/98603?figure=finding";

        Assert.That((await kit.SendAsync(Super, HttpMethod.Get, Route("classes-not-held") + Rows)).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await kit.SendAsync(Narrow, HttpMethod.Get, Route("classes-not-held") + Rows)).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // ---- TC-REP-R46: a figure lists what it counts ----

    [GeneratedRegex("([0-9]+) weeks")]
    private static partial Regex WeeksIn();

    [GeneratedRegex("Attendance ([0-9]+)%")]
    private static partial Regex PercentIn();

    [Test]
    public async Task TC_REP_R46_01_every_figure_that_opens_lists_as_many_rows_as_it_says()
    {
        var opened = 0;
        foreach (var key in Six.Append("mcq-adherence"))
        {
            var report = await GetAsync(Super, Route(key));
            var columns = report["columns"]!.AsArray();
            foreach (var row in report["rows"]!.AsArray())
            {
                for (var i = 0; i < columns.Count; i++)
                {
                    if (Text(columns[i]!["opens"]) != "true" || Text(columns[i]!["kind"]) == "percent")
                    {
                        continue;
                    }

                    var behind = await GetAsync(Super, $"{Route(key)}/rows/{Id(row)}?figure={Text(columns[i]!["key"])}");
                    opened++;
                    var said = Text(row!["cells"]![i]);
                    var count = key switch
                    {
                        "classes-not-held" or "subjects-not-taught" => WeeksIn().Matches(said).Sum(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)),
                        "low-attendance" => 1,
                        _ => int.Parse(said, CultureInfo.InvariantCulture),
                    };
                    Assert.That(behind["rows"]!.AsArray(), Has.Count.EqualTo(count), $"{key}, class {Id(row)}, {Text(columns[i]!["key"])}");
                }
            }
        }

        Assert.That(opened, Is.GreaterThan(10));
        Assert.That((await GetAsync(Super, Route("forms-not-filled")))["columns"]!.AsArray().Select(c => Text(c!["opens"])), Has.All.EqualTo("false"));
    }

    [Test]
    public async Task TC_REP_R46_02_the_listed_sessions_give_the_attendance_shown()
    {
        var week = Sunday(Today);
        await TestDatabase.ExecuteAsync("delete from classes.class_attendance a using classes.class_sessions s where s.id = a.session_id and s.class_id = 98611");
        await MarkAsync(week, 98611, 0, 1, 1, 4);
        await MarkAsync(week, 98611, 0, 3, 1, 1);

        var report = await GetAsync(Super, Route("low-attendance"));

        foreach (var row in report["rows"]!.AsArray())
        {
            var sessions = Rows(await GetAsync(Super, $"{Route("low-attendance")}/rows/{Id(row)}?figure=finding")).Select(r => r.Split('|')).ToList();
            var share = sessions.Sum(s => decimal.Parse(s[1], CultureInfo.InvariantCulture)) / sessions.Sum(s => decimal.Parse(s[2], CultureInfo.InvariantCulture));
            var shown = PercentIn().Match(Text(row!["cells"]![3])).Groups[1].Value;
            Assert.That(Math.Round(share * 100, 0, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture), Is.EqualTo(shown), Line(row));
        }

        Assert.That(Ids(report), Is.EqualTo((int[])[98611, 98606]));
        Assert.That(Rows(await GetAsync(Super, Route("low-attendance") + "/rows/98611?figure=finding")), Is.EqualTo((string[])[$"{Iso(week.AddDays(1))}|1|4", $"{Iso(week.AddDays(3))}|1|1"]));
    }

    // ---- TC-REP-R8 and R35: files and the run log ----

    [GeneratedRegex("<tr>(.*?)</tr>", RegexOptions.Singleline)]
    private static partial Regex HtmlRow();

    [GeneratedRegex("<td>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex HtmlCell();

    [Test]
    public async Task TC_REP_R8_03_and_R35_04_each_report_runs_as_screen_files_and_rows_with_the_same_classes_and_is_logged()
    {
        var figures = new Dictionary<string, string> { ["forms-late"] = "late", ["classes-not-held"] = "finding", ["subjects-not-taught"] = "finding", ["low-attendance"] = "finding", ["pending-work"] = "notFilled" };
        foreach (var key in Six)
        {
            await TestDatabase.ExecuteAsync("truncate platform.report_runs restart identity");
            var screen = await GetAsync(Super, Route(key));
            var shown = screen["rows"]!.AsArray().Select(r => r!["cells"]!.AsArray().Select(Text).ToArray()).ToList();
            var labels = screen["columns"]!.AsArray().Select(c => Text(c!["label"])).ToArray();
            var file = await kit.DownloadAsync(Super, Route(key) + "/download?format=xlsx");
            var pdf = await kit.DownloadAsync(Super, Route(key) + "/download?format=pdf");

            Assert.That(shown, Is.Not.Empty, key);
            Assert.That((file.Status, pdf.Status), Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.OK)), key + " " + file.Text + pdf.Text);
            Assert.That(pdf.Disposition, Does.Contain(Text(screen["title"]).Replace(' ', '-') + ".pdf"), key);
            using var book = file.Workbook();
            Assert.That(book.Worksheets.Count, Is.EqualTo(1), key);
            var sheet = book.Worksheets.First();
            var heading = sheet.Column(1).CellsUsed().First(c => c.GetString().StartsWith(ScopeNote, StringComparison.Ordinal)).Address.RowNumber;
            var table = Enumerable.Range(heading + 1, shown.Count + 1).Select(row => Enumerable.Range(1, labels.Length).Select(column => sheet.Cell(row, column).GetString()).ToArray()).ToList();
            Assert.That(table, Is.EqualTo(shown.Prepend(labels).ToList()), key);
            Assert.That(sheet.Row(heading + shown.Count + 2).IsEmpty(), Is.True, key);
            var drawn = HtmlRow().Matches(renderer.Html!).Select(r => HtmlCell().Matches(r.Groups[1].Value).Select(c => c.Groups[1].Value).ToArray()).Where(r => r.Length > 0).ToList();
            Assert.That(drawn, Is.EqualTo(shown), key);

            var runs = 3;
            if (figures.TryGetValue(key, out var figure))
            {
                await GetAsync(Super, $"{Route(key)}/rows/{Id(screen["rows"]![0])}?figure={figure}");
                runs++;
            }

            var recorded = await TestDatabase.ScalarAsync<string>("select string_agg(report_key || ' ' || kind, ';' order by id) from platform.report_runs", TestDatabase.OwnerConnection);
            string[] kinds = [$"{key} view", $"{key} xlsx", $"{key} pdf", $"{key} detail"];
            Assert.That(recorded.Split(';'), Is.EqualTo(kinds.Take(runs)));
        }
    }

    // ---- TC-REP-R11-03: a read that stopped at its cap ----

    [Test]
    public async Task TC_REP_R11_03_a_loader_at_its_row_cap_gives_422_and_no_figures()
    {
        var week = Sunday(Today);
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
            + $"select 98601, {TeacherAlif}, date '{Iso(week.AddDays(1))}', 1, {Super} from generate_series(1, 100000)");
        using var patient = Kit(clock, services => services.AddSingleton(ReportLimits.Default with { Time = TimeSpan.FromMinutes(1) }));

        var reply = await patient.SendAsync(Super, HttpMethod.Get, Route("forms-not-filled"));

        Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "This report is too large to show.")), reply.Body);
    }

    // ---- TC-REP-R48: one class ----

    [GeneratedRegex(@"'\{([0-9,]*)\}'")]
    private static partial Regex ArrayParameter();

    // The server's statement log is the witness: it holds every parameter of every query a request ran.
    [Test]
    public async Task TC_REP_R48_01_opening_a_class_asks_every_loader_for_that_class_only()
    {
        await TestDatabase.ExecuteAsync("alter role tsr_app set log_statement = 'all'");
        try
        {
            // A new API, so that its connections start after the setting.
            using var logged = Kit(clock);
            foreach (var (key, figure) in new[]
            {
                ("mcq-adherence", "expected"), ("pending-work", "notFilled"), ("forms-not-filled", "finding"), ("classes-not-held", "finding"),
                ("subjects-not-taught", "finding"), ("low-attendance", "finding"), ("forms-late", "late"),
            })
            {
                var before = (await TestDatabase.ServerLogAsync()).Length;

                await logged.SendAsync(Super, HttpMethod.Get, $"{Route(key)}/rows/98606?figure={figure}");

                var lists = ArrayParameter().Matches((await TestDatabase.ServerLogAsync())[before..]).Select(m => m.Groups[1].Value)
                    .Where(list => list.Split(',').Any(id => id.StartsWith("986", StringComparison.Ordinal))).ToList();
                Assert.That(lists, Is.Not.Empty, key);
                Assert.That(lists, Has.All.EqualTo("98606"), key);
            }
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter role tsr_app reset log_statement");
        }
    }

    [Test]
    public async Task TC_REP_R48_01_a_class_that_is_not_there_to_open_is_not_found_after_access_and_the_figure()
    {
        // 0, a word, a class of another gender, one with nothing to list.
        foreach (var id in new[] { "0", "abc", "98608", "98601" })
        {
            var reply = await kit.SendAsync(Super, HttpMethod.Get, $"{Route("forms-late")}/rows/{id}?figure=late");
            Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.NotFound, "Class not found")), id);
        }

        var figureFirst = await kit.SendAsync(Super, HttpMethod.Get, Route("forms-late") + "/rows/0?figure=teacher");
        var accessFirst = await kit.SendAsync(Plain, HttpMethod.Get, Route("forms-late") + "/rows/0?figure=teacher&from=x");
        var datesBeforeFigure = await kit.SendAsync(Super, HttpMethod.Get, Route("forms-late") + "/rows/0?figure=teacher&from=x");

        Assert.That((figureFirst.Status, figureFirst.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "Unknown figure")));
        Assert.That(accessFirst.Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(datesBeforeFigure.Detail, Is.EqualTo("from and to must be dates as YYYY-MM-DD, from not after to"));
    }

    // ---- TC-REP-R14-03: access at the moment of the run ----

    [Test]
    public async Task TC_REP_R14_03_a_member_without_reports_is_refused_and_a_class_taken_away_is_gone_at_once()
    {
        foreach (var key in Six)
        {
            var reply = await kit.SendAsync(Plain, HttpMethod.Get, Route(key));
            Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "You do not have permission to do that")), key);
        }

        Assert.That(Ids(await GetAsync(Coordinator, Route("forms-not-filled"))), Is.EqualTo((int[])[98602]));

        await TestDatabase.ExecuteAsync("update classes.classes set city = 'Else' where id = 98602");

        Assert.That(Ids(await GetAsync(Coordinator, Route("forms-not-filled"))), Is.Empty);
        var gone = await kit.SendAsync(Coordinator, HttpMethod.Get, Route("pending-work") + "/rows/98602?figure=notFilled");
        Assert.That(gone.Status, Is.EqualTo(HttpStatusCode.NotFound));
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
