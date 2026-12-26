using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Identity.Api;
using Tsr.Platform.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// The saved report MCQ Adherence (issue 452), through the API as the limited role on an invented seed: it shows what the old report shows, its files hold what the screen shows,
/// it never reaches past the reader and each successful run is logged.
/// Classes (level order SALMAN, ABUZAR, MIQDAD, BILAL): 98501 gents MIQDAD Solo (1 of 2 conducted), 98502 gents ABUZAR Solo (1 of 2, ties with 98501), 98503 gents SALMAN Else (0 of 3), 98504 ladies MIQDAD Lady (2 of 2),
/// 98505 closed, 98506 the demo class AYD1, 98507 gents MIQDAD Else with no teacher (0 of 2), 98508 gents BILAL with no standard MCQ, 98509 gents MIQDAD Else (1 of 2, ties within one level), 98510 gents MIQDAD Solo (2 of 2), 98511 gents SALMAN Else (1 of 3, a fraction).
/// </summary>
public sealed partial class SavedReportTests
{
    private const int Super = 929001;
    private const int GentsAdmin = 929002;
    private const int LadiesAdmin = 929003;
    private const int Coordinator = 929004;
    private const int BothCoordinator = 929005;
    private const int Narrow = 929006;
    private const int Plain = 929007;
    private const int TeacherAlif = 929011;
    private const int TeacherBa = 929012;
    private const int TeacherLady = 929013;

    private const string Route = "/saved-reports/mcq-adherence";
    private const string ScopeNote = "Only the classes you may see";

    private static readonly string[] McqSheetHeaders =
    [
        "Class Code", "Level", "Teacher", "Location", "Expected", "Conducted", "Pending", "Skipped", "Adherence %", "MCQ Code", "Topic", "Subject", "Lesson", "MCQ Name", "Status", "Published At",
    ];

    private readonly Dictionary<int, int> userIds = [];
    private readonly FakeRenderer renderer = new();
    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services => services.AddSingleton<IPdfRenderer>(renderer));

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.report_runs restart identity; truncate assessment.spot_quiz_responses, assessment.spot_quiz_questions, assessment.spot_quizzes, assessment.standard_mcqs, "
            + "classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade");
        foreach (var (token, name, gender) in new (int, string, string)[]
        {
            (Super, "T9 Super", "1"), (GentsAdmin, "T9 Gents Admin", "1"), (LadiesAdmin, "T9 Ladies Admin", "2"), (Coordinator, "T9 Coordinator", "1"), (BothCoordinator, "T9 Both", "1"),
            (Narrow, "T9 Narrow", "1"), (Plain, "T9 Plain", "1"), (TeacherAlif, "T9 Teacher Alifzed", "1"), (TeacherBa, "T9 Teacher Barzed", "1"), (TeacherLady, "T9 Teacher Cerzed", "2"),
        })
        {
            userIds[token] = await MembershipTestKit.AddMemberAsync(token, name, gender);
        }

        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({userIds[Super]}, 1), ({userIds[GentsAdmin]}, 3), ({userIds[LadiesAdmin]}, 4), ({userIds[Coordinator]}, 5), ({userIds[BothCoordinator]}, 5), ({userIds[Narrow]}, 5); "
            + $"insert into access.user_permissions (user_id, permission) values ({userIds[Narrow]}, 'reports:read:all'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'solo'), (2, {BothCoordinator}, 1, 'solo'), (3, {BothCoordinator}, 2, 'lady'), (4, {Narrow}, 1, 'solo'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (1, 'city', false, 'Solo'), (2, 'city', false, 'Solo'), (3, 'city', false, 'Lady'), (4, 'city', false, 'Solo'); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (2, 'AG', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3), (4, 'BL', 'BILAL', 4) "
            + "on conflict (id) do update set name = excluded.name, sort_order = excluded.sort_order");
        await SeedClassesAsync();
        await SeedMcqsAsync();
    }

    private static async Task SeedClassesAsync()
    {
        var rows = new (int Id, string Code, int Level, int? Teacher, int Gender, string City, string Status)[]
        {
            (98501, "T9-G-1", 3, TeacherAlif, 1, "Solo", "A"), (98502, "T9-G-2", 2, TeacherBa, 1, "Solo", "A"), (98503, "T9-G-3", 1, TeacherAlif, 1, "Else", "A"),
            (98504, "T9-L-4", 3, TeacherLady, 2, "Lady", "A"), (98505, "T9-G-5", 3, TeacherAlif, 1, "Solo", "I"), (98506, "AYD1", 3, TeacherAlif, 1, "Solo", "A"),
            (98507, "T9-G-7", 3, null, 1, "Else", "A"), (98508, "T9-G-8", 4, TeacherAlif, 1, "Solo", "A"), (98509, "T9-G-9", 3, TeacherBa, 1, "Else", "A"), (98510, "T9-G-10", 3, TeacherBa, 1, "Solo", "A"), (98511, "T9-G-11", 1, TeacherAlif, 1, "Else", "A"),
        };
        var values = string.Join(", ", rows.Select(c =>
            $"({c.Id}, '{c.Code}', 1, 'l{c.Id}', 'Class', {c.Level}, {c.Teacher?.ToString(CultureInfo.InvariantCulture) ?? "null"}, {c.Gender}, 'Offline', '{c.Status}', '{c.City}', 'T9 Hall', {Super}, date '2019-01-07')"));
        await TestDatabase.ExecuteAsync("insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, city, location, created_by, started_on) values " + values);
    }

    private static async Task SeedMcqsAsync()
    {
        await TestDatabase.ExecuteAsync(
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order, created_by) values "
            + "('T9S1', 1, 1, 'Tp', 'S', 'L', 'Salman one', 1, 929001), ('T9S2', 1, 1, 'Tp', 'S', 'L', 'Salman two', 2, 929001), ('T9S3', 1, 1, 'Tp', 'S', 'L', 'Salman three', 3, 929001), ('T9A1', 1, 2, 'Tp', 'S', 'L', 'Abuzar one', 1, 929001), ('T9A2', 1, 2, 'Tp', 'S', 'L', 'Abuzar two', 2, 929001), "
            + "('T9M1', 1, 3, 'Tp', 'B subject', 'L', 'Miqdad one', 1, 929001), ('T9M2', 1, 3, 'Tp', 'A subject', 'L', 'Miqdad two', 2, 929001)");

        // (class, code, published): a copy without a publish time is pending; no copy is skipped.
        var copies = new (int Class, string Code, bool Published)[]
        {
            (98501, "T9M1", true), (98501, "T9M2", false), (98502, "T9A1", true), (98504, "T9M1", true), (98504, "T9M2", true), (98505, "T9M1", true), (98506, "T9M1", true),
            (98507, "T9M1", false), (98509, "T9M2", true), (98510, "T9M1", true), (98510, "T9M2", true), (98511, "T9S1", true),
        };
        var values = string.Join(", ", copies.Select((c, i) =>
            $"({998601 + i}, 'T9Q{i}', '{c.Code}', 1, 3, 'q', {c.Class}, 1, 'Tp', {(c.Published ? "timestamptz '2019-03-10 10:11:12+00'" : "null")}, {(c.Published ? "929011" : "null")}, 929011)"));
        await TestDatabase.ExecuteAsync("insert into assessment.spot_quizzes (id, code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, topic, published_at, published_by, created_by) values " + values);
    }

    // ---- reading helpers ----

    private async Task<JsonNode> GetAsync(int caller, string url)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, url);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + reply.Body);
        return reply.Json!;
    }

    private static string Cell(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static int[] Ids(JsonNode report) => [.. report["rows"]!.AsArray().Select(r => r!["id"]!.GetValue<int>())];

    private static readonly string[] OldFields = ["class", "level", "teacher", "expected", "conducted", "pending", "skipped", "adherencePercent"];

    /// <summary>One line per class in the order answered: id and every figure as its JSON text.</summary>
    private static List<string> OldLines(JsonNode report) =>
        [.. report["classes"]!.AsArray().Select(c => string.Join('|', OldFields.Select(f => Cell(c![f])).Prepend(Cell(c!["classId"]))))];

    private static List<string> NewLines(JsonNode report) =>
        [.. report["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Cell).Prepend(Cell(r!["id"]))))];

    private async Task<XLWorkbook> WorkbookAsync(int caller, string url)
    {
        var file = await kit.DownloadAsync(caller, url);
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + file.Text);
        return file.Workbook();
    }

    /// <summary>The table under <paramref name="headingStart"/>: the header row and the rows up to the first blank one, each cell as text.</summary>
    private static List<string[]> SheetTable(XLWorkbook book, string headingStart, int columns)
    {
        var sheet = book.Worksheets.First();
        var heading = sheet.Column(1).CellsUsed().First(c => c.GetString().StartsWith(headingStart, StringComparison.Ordinal)).Address.RowNumber;
        var table = new List<string[]>();
        for (var row = heading + 1; !sheet.Row(row).IsEmpty(); row++)
        {
            table.Add([.. Enumerable.Range(1, columns).Select(column => sheet.Cell(row, column).GetString())]);
        }

        return table;
    }

    private static List<string[]> Csv(string text)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && quoted && i + 1 < text.Length && text[i + 1] == '"')
            {
                field.Append(c);
                i++;
            }
            else if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && c is ',' or '\n')
            {
                fields.Add(field.ToString());
                field.Clear();
                if (c == '\n')
                {
                    rows.Add([.. fields]);
                    fields.Clear();
                }
            }
            else
            {
                field.Append(c);
            }
        }

        return rows;
    }

    // ---- TC-REP-R40-01: the old and the new report answer alike ----

    // The classes each reader gets, worst first, for each gender asked; a reader locked to one gender gets it whatever is asked. Every one of these reads answers 200 on both reports.
    private static readonly int[] AllGents = [98503, 98507, 98511, 98502, 98501, 98509, 98510];
    private static readonly int[] Ladies = [98504];
    private static readonly int[] Solo = [98502, 98501, 98510];

    private static readonly (int Reader, int Gender, int[] Classes)[] Expected =
    [
        (Super, 1, AllGents), (Super, 2, Ladies),
        (GentsAdmin, 1, AllGents), (GentsAdmin, 2, AllGents),
        (LadiesAdmin, 1, Ladies), (LadiesAdmin, 2, Ladies),
        (Coordinator, 1, Solo), (Coordinator, 2, Solo),
        (BothCoordinator, 1, Solo), (BothCoordinator, 2, Ladies),
        (Narrow, 1, Solo), (Narrow, 2, []),
    ];

    [Test]
    public async Task TC_REP_R40_01_every_reader_and_gender_gets_the_same_classes_figures_and_order_from_both_reports()
    {
        foreach (var (reader, gender, classes) in Expected)
        {
            var old = await kit.SendAsync(reader, HttpMethod.Get, $"/reports/mcq-adherence?gender={gender}");
            var now = await kit.SendAsync(reader, HttpMethod.Get, $"{Route}?gender={gender}");
            var who = $"reader {reader}, gender {gender}";

            Assert.That((old.Status, now.Status), Is.EqualTo((HttpStatusCode.OK, HttpStatusCode.OK)), who + " " + old.Body + " " + now.Body);
            Assert.That(Ids(now.Json!), Is.EqualTo(classes), who);
            Assert.That(NewLines(now.Json!), Is.EqualTo(OldLines(old.Json!)), who);
            Assert.That(Cell(now.Json!["filters"]!["gender"]!["value"]), Is.EqualTo(Cell(old.Json!["gender"])), who);
            Assert.That(Cell(now.Json!["filters"]!["level"]!["choices"]), Is.EqualTo(Cell(old.Json!["levels"])), who);
        }

        // The seed reaches a fraction: 1 of 3.
        var fraction = (await GetAsync(Super, Route))["rows"]!.AsArray().Single(r => r!["id"]!.GetValue<int>() == 98511)!;
        Assert.That(Cell(fraction["cells"]![7]), Is.EqualTo("33.3"));
    }

    [Test]
    public async Task A_level_and_a_search_narrow_the_rows_and_keep_every_level_choice()
    {
        var report = await GetAsync(Super, Route + "?level=miqdad&search=%20barzed%20");

        Assert.That(Ids(report), Is.EqualTo((int[])[98509, 98510]));
        Assert.That(Cell(report["filters"]!["level"]!["value"]), Is.EqualTo("\"MIQDAD\""));
        Assert.That(Cell(report["filters"]!["level"]!["choices"]), Is.EqualTo("[\"SALMAN\",\"MIQDAD\",\"ABUZAR\"]"));
        Assert.That(Cell(report["filters"]!["search"]), Is.EqualTo("\"barzed\""));
        Assert.That(Ids(await GetAsync(Super, Route + "?search=g-7")), Is.EqualTo((int[])[98507]));

        var unknown = await kit.SendAsync(Super, HttpMethod.Get, Route + "?level=NOPE");
        Assert.That((unknown.Status, unknown.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "Unknown level")));
        Assert.That((await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/nope")).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // ---- TC-REP-R8: the files ----

    [Test]
    public async Task TC_REP_R8_01_the_workbook_holds_the_screens_rows_and_the_old_spreadsheets_rows_of_those_classes()
    {
        var screen = await GetAsync(Super, Route + "?level=MIQDAD");
        var old = await kit.DownloadAsync(Super, "/reports/mcq-adherence/download-all?classIds=" + string.Join(',', Ids(screen)));
        using var book = await WorkbookAsync(Super, Route + "/download?format=xlsx&level=MIQDAD");

        var classes = SheetTable(book, ScopeNote, 8);
        Assert.That(classes[0], Is.EqualTo((string[])["Class", "Level", "Teacher", "Expected", "Conducted", "Pending", "Skipped", "Adherence %"]));
        var shown = screen["rows"]!.AsArray().Select(r => r!["cells"]!.AsArray().Select(FileText).ToArray()).ToList();
        Assert.That(classes.Skip(1), Is.EqualTo(shown));

        var mcqs = SheetTable(book, "Standard MCQs", 16);
        var expected = Csv(old.Text);
        Assert.That(expected, Has.Count.GreaterThan(1), old.Text);
        Assert.That(mcqs[0], Is.EqualTo(McqSheetHeaders));
        Assert.That(mcqs, Is.EqualTo(expected));
    }

    private static string FileText(JsonNode? cell) => cell switch
    {
        null => string.Empty,
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => double.Parse(cell.ToJsonString(), CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
    };

    [GeneratedRegex("<tr>(.*?)</tr>", RegexOptions.Singleline)]
    private static partial Regex HtmlRow();

    [GeneratedRegex("<td>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex HtmlCell();

    [Test]
    public async Task TC_REP_R8_02_the_pdf_page_holds_the_same_classes_order_and_figures_as_the_screen()
    {
        var screen = await GetAsync(Coordinator, Route);

        var file = await kit.DownloadAsync(Coordinator, Route + "/download?format=pdf");

        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK), file.Text);
        Assert.That(file.Disposition, Does.Contain("MCQ-adherence.pdf"));
        var rows = HtmlRow().Matches(renderer.Html!).Select(r => HtmlCell().Matches(r.Groups[1].Value).Select(c => c.Groups[1].Value).ToArray()).Where(r => r.Length > 0).ToList();
        var shown = screen["rows"]!.AsArray().Select(r => r!["cells"]!.AsArray().Select(FileText).ToArray()).ToList();
        Assert.That(rows, Is.Not.Empty);
        Assert.That(rows, Is.EqualTo(shown));
        Assert.That(renderer.Html, Does.Not.Contain("Standard MCQs"), "the MCQ list is in the Excel file only");
    }

    [Test]
    public async Task TC_REP_R10_01_the_answer_and_both_files_state_the_filters_in_force_and_the_scope_note()
    {
        var screen = await GetAsync(Super, Route + "?gender=1&level=MIQDAD&search=barzed");
        using var book = await WorkbookAsync(Super, Route + "/download?format=xlsx&gender=1&level=MIQDAD&search=barzed");
        var pdf = await kit.DownloadAsync(Super, Route + "/download?format=pdf&gender=2");

        Assert.That(Cell(screen["scopeNote"]), Is.EqualTo($"\"{ScopeNote}\""));
        Assert.That(Cell(screen["filters"]), Is.EqualTo("{\"gender\":{\"value\":1,\"choices\":[1,2]},\"level\":{\"value\":\"MIQDAD\",\"choices\":[\"SALMAN\",\"MIQDAD\",\"ABUZAR\"]},\"search\":\"barzed\",\"country\":{\"value\":null,\"choices\":[]},\"city\":{\"value\":null,\"choices\":[\"Else\",\"Solo\"]}}"));
        Assert.That(book.Worksheets.First().CellsUsed().Select(c => c.GetString()), Does.Contain(ScopeNote + ". Gender: gents. Level: MIQDAD. Search: barzed. Country: all. City: all"));
        Assert.That(pdf.Status, Is.EqualTo(HttpStatusCode.OK), pdf.Text);
        Assert.That(renderer.Html, Does.Contain(ScopeNote + ". Gender: ladies. Level: all. Search: none. Country: all. City: all"));
    }

    // ---- TC-REP-R14: access at the moment of the run ----

    [Test]
    public async Task TC_REP_R14_01_a_class_taken_from_a_coordinator_is_gone_from_the_screen_the_rows_behind_it_and_the_download()
    {
        Assert.That(Ids(await GetAsync(Coordinator, Route)), Does.Contain(98501));

        await TestDatabase.ExecuteAsync("update classes.classes set city = 'Else' where id = 98501");

        Assert.That(Ids(await GetAsync(Coordinator, Route)), Is.EqualTo((int[])[98502, 98510]));
        var detail = await kit.SendAsync(Coordinator, HttpMethod.Get, Route + "/rows/98501?figure=expected");
        Assert.That((detail.Status, detail.Detail), Is.EqualTo((HttpStatusCode.NotFound, "Class not found")));
        var file = await kit.DownloadAsync(Coordinator, Route + "/download?format=xlsx");
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK), file.Text);
        Assert.That(string.Join('\n', file.Cells()), Does.Contain("T9-G-2").And.Not.Contain("T9-G-1\n"));
    }

    // ---- TC-REP-R35: the run log ----

    [Test]
    public async Task TC_REP_R35_01_each_successful_run_is_recorded_without_the_search_text()
    {
        const string Filters = "?gender=1&level=MIQDAD&search=alifzed";
        var screen = await GetAsync(Super, Route + Filters);
        var detail = await GetAsync(Super, Route + "/rows/98501?figure=expected&gender=1");
        var ladies = await GetAsync(Super, Route + "?gender=2");
        using var book = await WorkbookAsync(Super, Route + "/download" + Filters + "&format=xlsx");
        var pdf = await kit.DownloadAsync(Super, Route + "/download" + Filters + "&format=pdf");
        await kit.SendAsync(Plain, HttpMethod.Get, Route);
        await kit.SendAsync(Super, HttpMethod.Get, Route + "?level=NOPE");
        await kit.SendAsync(Super, HttpMethod.Get, Route + "/rows/98501?figure=nope");

        Assert.That(pdf.Status, Is.EqualTo(HttpStatusCode.OK), pdf.Text);
        var classes = screen["rows"]!.AsArray().Count;
        var mcqs = SheetTable(book, "Standard MCQs", 16).Count - 1;
        var recorded = await TestDatabase.ScalarAsync<string>(
            "select string_agg(concat_ws(' ', user_id, report_key, version, kind, gender, coalesce(level::text, '-'), searched, rows, created_at > now() - interval '5 minutes'), ';' order by id) from platform.report_runs",
            TestDatabase.OwnerConnection);
        var user = userIds[Super];
        Assert.That(recorded.Split(';'), Is.EqualTo((string[])
        [
            $"{user} mcq-adherence 1 view 1 MIQDAD t {classes} t",
            $"{user} mcq-adherence 1 detail 1 - f {detail["rows"]!.AsArray().Count} t",
            $"{user} mcq-adherence 1 view 2 - f {ladies["rows"]!.AsArray().Count} t",
            $"{user} mcq-adherence 1 xlsx 1 MIQDAD t {classes + mcqs} t",
            $"{user} mcq-adherence 1 pdf 1 MIQDAD t {classes} t",
        ]));
        Assert.That(classes, Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs r", "r::text ilike '%alifzed%'"), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R35_02_a_log_that_cannot_be_written_does_not_fail_the_report()
    {
        await TestDatabase.ExecuteAsync("revoke insert on platform.report_runs from tsr_app");
        try
        {
            var report = await GetAsync(Super, Route);

            Assert.That(report["rows"]!.AsArray(), Is.Not.Empty);
            Assert.That(await MembershipTestKit.CountAsync("platform.report_runs"), Is.Zero);
        }
        finally
        {
            await TestDatabase.ExecuteAsync("grant insert on platform.report_runs to tsr_app");
        }
    }

    [Test]
    public async Task TC_REP_R35_03_completing_an_account_deletion_removes_that_members_runs()
    {
        await TestDeletionKit.ResetAsync();
        using var deletions = new TestDeletionKit(new FakeFirebase());
        await TestDeletionKit.AddAdminAsync();
        var target = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Target, TestDeletionKit.TargetMobile, []);
        var other = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Bystander, TestDeletionKit.BystanderMobile, []);
        await TestDatabase.ExecuteAsync(
            $"insert into platform.report_runs (user_id, report_key, version, kind, gender, searched, rows) values ({target}, 'mcq-adherence', 1, 'view', 1, false, 1), ({other}, 'mcq-adherence', 1, 'view', 1, false, 1)");
        var requestId = await TestDeletionKit.AddRequestAsync(TestDeletionKit.Target);

        var reply = await deletions.CompleteAsync(TestDeletionKit.Admin, requestId);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs", $"user_id = {target}"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs", $"user_id = {other}"), Is.EqualTo(1));

        // A file still being drawn when the deletion committed records its run afterwards.
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        await using var services = new ServiceCollection().AddSingleton(source).BuildServiceProvider();
        var request = new DefaultHttpContext { RequestServices = services };
        foreach (var user in new[] { target, other })
        {
            await PlatformCommands.RecordReportRunAsync(request, new ReportRun(user, "mcq-adherence", 1, "pdf", 1, null, false, 1), CancellationToken.None);
        }

        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs", $"user_id = {target}"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs", $"user_id = {other}"), Is.EqualTo(2));
    }

    [Test]
    public async Task A_pdf_that_cannot_be_drawn_is_503_and_is_not_a_run()
    {
        renderer.Down = true;
        try
        {
            var file = await kit.DownloadAsync(Super, Route + "/download?format=pdf");

            Assert.That(file.Status, Is.EqualTo(HttpStatusCode.ServiceUnavailable), file.Text);
            Assert.That(await MembershipTestKit.CountAsync("platform.report_runs"), Is.Zero);
        }
        finally
        {
            renderer.Down = false;
        }
    }

    private sealed class FakeRenderer : IPdfRenderer
    {
        public string? Html { get; private set; }

        public bool Down { get; set; }

        public Task<Result<byte[]>> RenderAsync(string html, CancellationToken ct)
        {
            Html = html;
            return Task.FromResult(Down ? Result.Fail<byte[]>("renderer down") : Result.Ok(Encoding.ASCII.GetBytes("%PDF-fake")));
        }
    }
}
