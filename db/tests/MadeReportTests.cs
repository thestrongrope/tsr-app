using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// A report made of any figures (issue 526, step 4a), through the API as the limited role on <see cref="SavedWeeklyWorld"/>: every figure equals the ready-made report it comes from, for each kind of reader, and nothing holds
/// a class outside their access. A coordinator may not make reports; here the coordinators are granted it, so that their narrower access is tried too.
/// </summary>
public sealed class MadeReportTests
{
    private const string Today = "2026-12-16";
    private const string Preview = "/saved-reports/preview";
    private const string Everything = "expected,filled,held,notHeld,notFilled,heldOfExpected,heldOfForms,attendance,students,minutes,arabic,aqaed,ahkam,akhlaq,other,late,mcqExpected,mcqConducted,mcqPending,mcqSkipped,mcqAdherence";

    private static readonly string[] SummaryKeys = Everything.Split(',')[..15];
    private static readonly string[] Shares = ["heldOfExpected", "heldOfForms", "attendance", "students", "minutes"];
    private static readonly (string Made, string Ready)[] McqKeys =
        [("mcqExpected", "expected"), ("mcqConducted", "conducted"), ("mcqPending", "pending"), ("mcqSkipped", "skipped"), ("mcqAdherence", "adherence")];

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = Kit(new FixedClock(At(Today)));

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SetUpAsync()
    {
        await SeedAsync(Today);
        await TestDatabase.ExecuteAsync(
            "update classes.class_sessions set duration = 40 where class_id = 98601 and conducted = 1; "
            + "insert into access.user_permissions (user_id, permission) select id, 'saved-reports:create:all' from identity.users where token in (929104, 929105, 929106)");
    }

    private static string Text(JsonNode? node) => node switch
    {
        null => "-",
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => node.ToJsonString(),
    };

    private static string Body(string columns, string more = "") =>
        $$"""{"columns":[{{string.Join(',', columns.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(c => $"\"{c}\""))}}]{{more}}}""";

    private async Task<JsonNode> GetAsync(int caller, string url)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, url);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + reply.Body);
        return reply.Json!;
    }

    private async Task<JsonNode> MakeAsync(int caller, string body, string query = "")
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Post, query.StartsWith('/') ? Preview + query : Preview + "?" + query, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), body + " " + reply.Body);
        return reply.Json!;
    }

    /// <summary>The cells of each row by column key, under the row's first cell.</summary>
    private static Dictionary<string, Dictionary<string, string>> ByRow(JsonNode report)
    {
        var keys = report["columns"]!.AsArray().Select(c => Text(c!["key"])).ToList();
        return report["rows"]!.AsArray().ToDictionary(r => Text(r!["cells"]![0]), r => keys.Zip(r!["cells"]!.AsArray().Select(Text)).ToDictionary(c => c.First, c => c.Second));
    }

    private static List<string> Lines(JsonNode report) => [.. report["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Text)))];

    [TestCase("")]
    [TestCase("&from=2026-10-01&to=2026-12-15")]
    public async Task TC_REP_R60_01_and_R14_05_every_figure_is_that_of_the_ready_made_report_for_each_reader_and_no_class_is_outside_their_access(string period)
    {
        var compared = 0;
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var query = $"gender={gender}{period}";
                var made = ByRow(await MakeAsync(reader, Body("class,level,teacher,city,country," + Everything), query));
                var summary = ByRow(await GetAsync(reader, "/saved-reports/class-summary?" + query));
                var late = ByRow(await GetAsync(reader, "/saved-reports/forms-late?" + query));
                var mcqs = ByRow(await GetAsync(reader, "/saved-reports/mcq-adherence?" + query));
                var every = await GetAsync(reader, "/saved-reports/weekly?" + query);

                Assert.That(made.Keys, Is.EqualTo(ByRow(every).Keys), $"reader {reader}, gender {gender}");
                foreach (var (code, cells) in made)
                {
                    foreach (var key in SummaryKeys)
                    {
                        var ready = summary.TryGetValue(code, out var of) ? of[key] : "-";
                        // The one difference: a share or average with nothing to count is empty, not 0 (REP-R65).
                        var expected = cells[key] == "-" && ready == "0" && Shares.Contains(key) ? "-" : ready;
                        Assert.That(cells[key], Is.EqualTo(expected), $"reader {reader}, {code}, {key}");
                        compared++;
                    }

                    Assert.That(cells["late"], Is.EqualTo(late.TryGetValue(code, out var filledLate) ? filledLate["late"] : "0"), $"reader {reader}, {code}, late");
                    foreach (var (key, ready) in McqKeys)
                    {
                        Assert.That(cells[key], Is.EqualTo(mcqs.TryGetValue(code, out var of) ? of[ready] : "-"), $"reader {reader}, {code}, {key}");
                    }
                }
            }
        }

        Assert.That(compared, Is.GreaterThan(300));
    }

    [Test]
    public async Task TC_REP_R59_01_and_R65_01_figures_of_every_group_stand_together_as_written()
    {
        var report = await MakeAsync(Super, Body("class,held,attendance,late,mcqAdherence,minutes,city"));

        Assert.That(Lines(report), Is.EqualTo((string[])
        [
            "WK-3|-|-|0|-|-|Else", "WK-11|4|50|2|-|-|Solo", "WK-2|2|-|0|0.0|-|Solo", "WK-1|3|100|0|50.0|40|Solo", "WK-4|1|-|0|0.0|-|Else", "WK-5|-|-|0|0.0|-|Solo", "WK-7|-|-|0|0.0|-|Else", "WK-6|-|-|1|-|-|Solo",
        ]));
        Assert.That(Text(report["scopeNote"]), Is.EqualTo("Only the classes you may see"));
        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-11-18","to":"2026-12-15","canChange":true}"""));
        Assert.That((await MakeAsync(Super, Body("class,mcqPending")))["filters"]!.AsObject().ContainsKey("period"), Is.False);
    }

    [Test]
    public async Task TC_REP_R61_01_and_R66_01_conditions_choose_the_rows_and_are_said_in_words()
    {
        var report = await MakeAsync(
            Super, Body("class,attendance", ""","conditions":[{"field":"attendance","is":"atMost","value":60},{"field":"city","is":"oneOf","values":["solo"]}],"orderBy":"attendance","descending":true"""));

        Assert.That(Lines(report), Is.EqualTo((string[])["WK-11|50"]));
        Assert.That(
            Text(report["scopeNote"]),
            Is.EqualTo("Only the classes you may see. Only classes with city solo. Only rows with Attendance at most 60%. Ordered by Attendance, highest first"));
    }

    [Test]
    public async Task TC_REP_R62_01_and_R64_01_a_group_is_worked_out_from_its_classes_which_open_with_the_filters_on_screen()
    {
        const string ByTeacher = ""","groupBy":"teacher","orderBy":"held","descending":true""";

        var all = await MakeAsync(Super, Body("held,attendance,mcqPending", ByTeacher));
        var narrowed = await MakeAsync(Super, Body("held,attendance,mcqPending", ByTeacher), "level=MIQDAD");
        var row = narrowed["rows"]!.AsArray().Single(r => Text(r!["cells"]![0]) == "Wk Teacher Ba")!;
        var classes = await MakeAsync(Super, Body("held,attendance,mcqPending", ByTeacher), $"/rows/{Text(row["id"])}?figure=held&level=MIQDAD");
        var every = await MakeAsync(Super, Body("held,attendance,mcqPending", ByTeacher), "/rows/98604?figure=classes");

        // Ba: 3 of 6 present in WK-11; Alif: 3 of 3 in WK-1, and WK-6 has no scheduled class, so nothing is counted for it.
        Assert.That(Lines(all), Is.EqualTo((string[])["Wk Teacher Ba|3|7|50|1", "Wk Teacher Alif|4|3|100|1", "-|1|-|-|0"]));
        Assert.That(Lines(narrowed), Is.EqualTo((string[])["Wk Teacher Alif|2|3|100|1", "Wk Teacher Ba|1|1|-|1", "-|1|-|-|0"]));
        Assert.That((Text(classes["title"]), Text(classes["figure"])), Is.EqualTo(("Wk Teacher Ba", "Held")));
        Assert.That(Lines(classes), Is.EqualTo((string[])["WK-4|MIQDAD|Wk Teacher Ba|1"]));
        Assert.That(Lines(every), Is.EqualTo((string[])["WK-11|SALMAN|Wk Teacher Ba", "WK-2|ABUZAR|Wk Teacher Ba", "WK-4|MIQDAD|Wk Teacher Ba"]));
    }

    [Test]
    public async Task TC_REP_R62_03_and_R14_05_each_grouping_holds_each_class_of_the_reader_once_and_no_other()
    {
        foreach (var reader in Readers)
        {
            var plain = Lines(await MakeAsync(reader, Body("class"))).Order().ToList();
            Assert.That(plain, Is.Not.Empty);
            foreach (var by in new[] { "teacher", "level", "city", "country" })
            {
                var body = Body("late", $",\"groupBy\":\"{by}\"");
                var groups = await MakeAsync(reader, body);
                List<string> opened = [];
                foreach (var row in groups["rows"]!.AsArray())
                {
                    var classes = Lines(await MakeAsync(reader, body, $"/rows/{Text(row!["id"])}?figure=classes")).Select(l => l.Split('|')[0]).ToList();
                    Assert.That(classes, Has.Count.EqualTo(row["cells"]![1]!.GetValue<int>()));
                    opened.AddRange(classes);
                }

                Assert.That(opened.Order(), Is.EqualTo(plain), $"reader {reader}, by {by}");
            }
        }

        // The coordinator's classes are those of the city Solo.
        Assert.That(Lines(await MakeAsync(Coordinator, Body("", ",\"groupBy\":\"city\""))), Is.EqualTo((string[])["Solo, India|5"]));
    }

    [Test]
    public async Task TC_REP_R22_01_only_who_may_make_reports_gets_a_preview()
    {
        await TestDatabase.ExecuteAsync("delete from access.user_permissions where permission = 'saved-reports:create:all'");
        foreach (var url in new[] { Preview, Preview + "/rows/98601?figure=held" })
        {
            foreach (var reader in new[] { Coordinator, BothCoordinator, Narrow, Plain, TeacherAlif })
            {
                // Refused before the body is read.
                Assert.That((await kit.SendAsync(reader, HttpMethod.Post, url, "[")).Status, Is.EqualTo(HttpStatusCode.Forbidden), $"{url} {reader}");
            }
        }

        foreach (var reader in new[] { Super, GentsAdmin, LadiesAdmin })
        {
            await MakeAsync(reader, Body("class"));
        }

        // Making reports does not give the reports themselves.
        await TestDatabase.ExecuteAsync($"insert into access.user_permissions (user_id, permission) select id, 'saved-reports:create:all' from identity.users where token = {Plain}");
        Assert.That((await kit.SendAsync(Plain, HttpMethod.Post, Preview, Body("class"))).Status, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase("", """{"columns":["class","marks"]}""", 422, "Unknown column: marks")]
    [TestCase("", "[", 422, "Invalid JSON body")]
    [TestCase("?level=NOPE", """{"columns":["class"]}""", 422, "Unknown level")]
    [TestCase("?from=2026-12-01", """{"columns":["class"]}""", 422, null)]
    [TestCase("/rows/98601?figure=held", """{"columns":["class","held"]}""", 422, "Unknown figure")]
    [TestCase("/rows/98601?figure=late", """{"columns":["held"],"groupBy":"level"}""", 422, "Unknown figure")]
    [TestCase("/rows/98608?figure=held", """{"columns":["held"],"groupBy":"level"}""", 404, "Group not found")]
    [TestCase("/rows/x?figure=held", """{"columns":["held"],"groupBy":"level"}""", 404, "Group not found")]
    public async Task TC_REP_R71_01_what_is_not_known_is_refused_with_its_reason(string at, string body, int status, string? detail)
    {
        var reply = await kit.SendAsync(Super, HttpMethod.Post, Preview + at, body);

        Assert.That((int)reply.Status, Is.EqualTo(status), reply.Body);
        if (detail is not null)
        {
            Assert.That(Text(reply.Json!["detail"]), Is.EqualTo(detail));
        }
    }

    [Test]
    public async Task TC_REP_R35_05_a_preview_is_recorded_without_its_conditions()
    {
        await MakeAsync(Super, Body("class", ""","conditions":[{"field":"city","is":"oneOf","values":["Else"]}]"""), "search=wk-4");

        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(concat_ws(' ', report_key, version, kind, gender, coalesce(level::text, '-'), searched, rows), ';') from platform.report_runs", TestDatabase.OwnerConnection),
            Is.EqualTo("preview 1 view 1 - t 1"));
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs r", "r::text ilike '%else%' or r::text ilike '%wk-4%'"), Is.Zero);
    }
}
