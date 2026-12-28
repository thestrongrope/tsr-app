using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using NUnit.Framework;
using Tsr.Platform.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// Saving, sharing, changing and deleting a report someone made (issue 526, step 4b), through the API as the limited role on <see cref="SavedWeeklyWorld"/>. Whoever may open reports may make one; sharing needs
/// saved-reports:create, which a super admin has by role and the gents admin here by name.
/// </summary>
public sealed class MadeReportSavingTests
{
    private const string Today = "2026-12-16";
    private const string Route = "/saved-reports";
    private const string NotAllowed = "You do not have permission to do that";
    private const string NotFound = "Report not found";
    private const string Low = """{"title":"Low attendance","columns":["class","held","attendance"],"conditions":[{"field":"attendance","is":"atMost","value":50},{"field":"city","is":"oneOf","values":["Solo"]}],"gender":1,"days":90}""";
    private const string ByCity = """{"title":"By city","columns":["held","mcqPending"],"groupBy":"city"}""";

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
            "truncate platform.made_reports restart identity cascade; "
            + $"insert into access.user_permissions (user_id, permission) select id, 'saved-reports:create:all' from identity.users where token = {GentsAdmin}");
    }

    private static string Text(JsonNode? node) => node switch
    {
        null => "-",
        JsonValue value when value.TryGetValue<string>(out var text) => text,
        _ => node.ToJsonString(),
    };

    private static List<string> Lines(JsonNode report) => [.. report["rows"]!.AsArray().Select(r => string.Join('|', r!["cells"]!.AsArray().Select(Text)))];

    private async Task<JsonNode> OkAsync(int caller, HttpMethod method, string url, string? body = null)
    {
        var reply = await kit.SendAsync(caller, method, url, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), url + " " + reply.Body);
        return reply.Json!;
    }

    private Task<JsonNode> GetAsync(int caller, string url) => OkAsync(caller, HttpMethod.Get, url);

    private async Task<string> SaveAsync(int caller, string body, bool shared = false)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Post, Route, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Created), reply.Body);
        var url = Route + "/" + Text(reply.Json!["key"]);
        if (shared)
        {
            await DoneAsync(caller, HttpMethod.Put, url + "/sharing", """{"shared":true}""");
        }

        return url;
    }

    private async Task DoneAsync(int caller, HttpMethod method, string url, string? body = null)
    {
        var reply = await kit.SendAsync(caller, method, url, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NoContent), url + " " + reply.Body);
    }

    private async Task RefusedAsync(int caller, HttpMethod method, string url, string? body, HttpStatusCode status, string detail)
    {
        var reply = await kit.SendAsync(caller, method, url, body);
        Assert.That((reply.Status, Text(reply.Json?["detail"])), Is.EqualTo((status, detail)), $"{caller} {method} {url}");
    }

    private async Task<List<string>> ListedAsync(int caller) =>
        [.. (await GetAsync(caller, Route))["groups"]!.AsArray().SelectMany(g => g!["reports"]!.AsArray().Select(r => $"{Text(g["title"])}: {Text(r!["title"])}, {Text(r["description"])}")).Where(l => !l.Contains("(new)", StringComparison.Ordinal))];

    [Test]
    public async Task TC_REP_R67_03_a_saved_report_opens_with_what_was_chosen_and_the_reader_may_ask_for_other_dates()
    {
        var url = await SaveAsync(Super, Low);

        var report = await GetAsync(Super, url);

        Assert.That(Lines(report), Is.EqualTo(Lines(await OkAsync(Super, HttpMethod.Post, Route + "/preview?from=2026-09-17&to=2026-12-15&gender=1", Low))));
        Assert.That(Lines(report), Is.Not.Empty);
        Assert.That(Text(report["title"]), Is.EqualTo("Low attendance"));
        Assert.That(Text(report["scopeNote"]), Is.EqualTo("Only the classes you may see. Only classes with city Solo. Only rows with Attendance at most 50%"));
        Assert.That(report["filters"]!["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-09-17","to":"2026-12-15","canChange":true}"""));
        Assert.That(report["made"]!.ToJsonString(), Is.EqualTo("""{"by":"Wk Super","mine":true,"shared":false,"canChange":true,"canRemove":true}"""));
        Assert.That(Text((await GetAsync(Super, url + "?from=2026-12-01&to=2026-12-15"))["filters"]!["period"]!["from"]), Is.EqualTo("2026-12-01"));
    }

    [Test]
    public async Task The_gender_it_was_saved_with_is_the_one_it_opens_with()
    {
        var url = await SaveAsync(Super, """{"title":"Ladies","columns":["class"],"gender":2}""");

        Assert.That(Lines(await GetAsync(Super, url)), Is.EqualTo((string[])["WK-L-8"]));
        Assert.That(Lines(await GetAsync(Super, url + "?gender=1")), Has.Count.EqualTo(8));
    }

    [TestCase("class-summary")]
    [TestCase("mcq-adherence")]
    public async Task TC_REP_R67_02_a_copy_of_a_ready_made_report_lists_the_same_classes_with_the_same_cells(string key)
    {
        string[] zeroIsEmpty = ["heldOfExpected", "heldOfForms", "attendance", "students", "minutes"];
        var definition = (await GetAsync(Super, $"{Route}/{key}/definition"))["definition"]!.AsObject();
        definition["title"] = "Copy";
        var url = await SaveAsync(Super, definition.ToJsonString());

        foreach (var gender in new[] { 1, 2 })
        {
            var ready = await GetAsync(Super, $"{Route}/{key}?gender={gender}");
            var copy = await GetAsync(Super, $"{url}?gender={gender}");
            var columns = copy["columns"]!.AsArray().Select(c => Text(c!["key"])).ToList();
            var expected = ready["rows"]!.AsArray().Zip(copy["rows"]!.AsArray(), (r, c) => string.Join('|', r!["cells"]!.AsArray().Select(Text).Select((cell, i) =>
                // A share or average with nothing to count is empty in a made report, not 0 (REP-R65).
                cell == "0" && zeroIsEmpty.Contains(columns[i]) && c!["cells"]![i] is null ? "-" : cell))).ToList();

            Assert.That(Lines(ready), Is.Not.Empty);
            Assert.That(Lines(copy), Has.Count.EqualTo(Lines(ready).Count));
            Assert.That(Lines(copy), Is.EqualTo(expected));
        }

        Assert.That(Text((await GetAsync(Super, $"{Route}/{key}"))["canCopy"]), Is.EqualTo("true"));
        Assert.That(Text((await GetAsync(Coordinator, $"{Route}/{key}"))["canCopy"]), Is.EqualTo("true"));
        Assert.That(Text((await GetAsync(Super, Route + "/conduction"))["canCopy"]), Is.EqualTo("false"));
        await RefusedAsync(Super, HttpMethod.Get, Route + "/conduction/definition", null, HttpStatusCode.NotFound, NotFound);
    }

    [Test]
    public async Task TC_REP_R6_01_nobody_changes_shares_or_deletes_a_ready_made_report()
    {
        const string refusal = "A ready-made report cannot be changed";
        await RefusedAsync(Super, HttpMethod.Put, Route + "/class-summary", Low, HttpStatusCode.UnprocessableEntity, refusal);
        await RefusedAsync(Super, HttpMethod.Put, Route + "/class-summary/sharing", """{"shared":false}""", HttpStatusCode.UnprocessableEntity, refusal);
        await RefusedAsync(Super, HttpMethod.Delete, Route + "/class-summary", null, HttpStatusCode.UnprocessableEntity, refusal);
    }

    [Test]
    public async Task TC_REP_R68_01_and_R69_01_a_private_report_is_its_makers_only_and_a_shared_one_names_its_maker()
    {
        var url = await SaveAsync(GentsAdmin, Low);

        Assert.That(await ListedAsync(GentsAdmin), Is.EqualTo((string[])["My reports: Low attendance, Made by you, only you see it"]));
        foreach (var other in new[] { Super, LadiesAdmin, Coordinator })
        {
            Assert.That(await ListedAsync(other), Is.Empty);
            foreach (var part in new[] { string.Empty, "/download?format=xlsx", "/rows/98601?figure=held" })
            {
                await RefusedAsync(other, HttpMethod.Get, url + part, null, HttpStatusCode.NotFound, NotFound);
            }
        }

        await RefusedAsync(Super, HttpMethod.Get, url + "/definition", null, HttpStatusCode.NotFound, NotFound);
        await DoneAsync(GentsAdmin, HttpMethod.Put, url + "/sharing", """{"shared":true}""");

        Assert.That(await ListedAsync(GentsAdmin), Is.EqualTo((string[])["My reports: Low attendance, Made by you, shared with staff"]));
        Assert.That(await ListedAsync(Coordinator), Is.EqualTo((string[])["Shared by staff: Low attendance, Made by Wk Gents Admin"]));
        Assert.That((await GetAsync(Coordinator, url))["made"]!.ToJsonString(), Is.EqualTo("""{"by":"Wk Gents Admin","mine":false,"shared":true,"canChange":false,"canRemove":false}"""));
        await RefusedAsync(Plain, HttpMethod.Get, url, null, HttpStatusCode.Forbidden, NotAllowed);
    }

    [Test]
    public async Task TC_REP_R14_06_a_shared_report_shows_each_reader_only_their_own_classes()
    {
        var each = await SaveAsync(Super, """{"title":"Every class","columns":["class","held"]}""", shared: true);
        var grouped = await SaveAsync(Super, ByCity, shared: true);
        var checkedFiles = 0;
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                // The weekly report lists every class the reader may see.
                var mine = (await GetAsync(reader, $"{Route}/weekly?gender={gender}"))["rows"]!.AsArray().Select(r => Text(r!["cells"]![0])).ToHashSet();
                Assert.That((await GetAsync(reader, $"{each}?gender={gender}"))["rows"]!.AsArray().Select(r => Text(r!["cells"]![0])), Is.EquivalentTo(mine), $"reader {reader}, gender {gender}");

                var groups = (await GetAsync(reader, $"{grouped}?gender={gender}"))["rows"]!.AsArray();
                Assert.That(groups.Sum(g => g!["cells"]![1]!.GetValue<int>()), Is.EqualTo(mine.Count));
                foreach (var group in groups)
                {
                    var behind = await GetAsync(reader, $"{grouped}/rows/{group!["id"]}?figure=classes&gender={gender}");
                    Assert.That(behind["rows"]!.AsArray().Select(r => Text(r!["cells"]![0])), Is.SubsetOf(mine));
                }

                var file = await kit.DownloadAsync(reader, $"{each}/download?format=xlsx&gender={gender}");
                Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK));
                using var book = file.Workbook();
                var cells = book.Worksheet(1).CellsUsed().Select(c => c.GetString()).Where(c => c.StartsWith("WK-", StringComparison.Ordinal) || c == "AYD1");
                Assert.That(cells, Is.EquivalentTo(mine));
                checkedFiles++;
            }
        }

        Assert.That(checkedFiles, Is.EqualTo(12));
    }

    [Test]
    public async Task TC_REP_R5_01_each_change_is_a_version_and_the_run_log_says_which_one_ran()
    {
        var url = await SaveAsync(GentsAdmin, Low);
        await GetAsync(GentsAdmin, url);

        await OkAsync(GentsAdmin, HttpMethod.Put, url, ByCity);
        var report = await GetAsync(GentsAdmin, url);

        Assert.That((Text(report["title"]), Text(report["version"])), Is.EqualTo(("By city", "2")));
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                $"select string_agg(concat_ws(' ', v.version, v.title, u.token, v.definition ? 'title'), ';' order by v.version) from platform.made_report_versions v join identity.users u on u.id = v.changed_by", TestDatabase.OwnerConnection),
            Is.EqualTo($"1 Low attendance {GentsAdmin} f;2 By city {GentsAdmin} f"));
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(report_key || ' ' || version, ';' order by id) from platform.report_runs", TestDatabase.OwnerConnection), Is.EqualTo("made-1 1;made-1 2"));
    }

    [Test]
    public async Task TC_REP_R70_01_the_maker_or_a_super_admin_stops_sharing_or_deletes_and_nobody_else()
    {
        var url = await SaveAsync(GentsAdmin, Low, shared: true);
        const string stop = """{"shared":false}""";

        await RefusedAsync(LadiesAdmin, HttpMethod.Put, url + "/sharing", stop, HttpStatusCode.Forbidden, NotAllowed);
        await RefusedAsync(LadiesAdmin, HttpMethod.Delete, url, null, HttpStatusCode.Forbidden, NotAllowed);
        foreach (var other in new[] { Super, LadiesAdmin })
        {
            await RefusedAsync(other, HttpMethod.Put, url, ByCity, HttpStatusCode.Forbidden, NotAllowed);
        }

        await DoneAsync(Super, HttpMethod.Put, url + "/sharing", stop);
        await RefusedAsync(Coordinator, HttpMethod.Get, url, null, HttpStatusCode.NotFound, NotFound);
        await RefusedAsync(Super, HttpMethod.Delete, url, null, HttpStatusCode.NotFound, NotFound);
        await GetAsync(GentsAdmin, url);

        await DoneAsync(GentsAdmin, HttpMethod.Put, url + "/sharing", """{"shared":true}""");
        await DoneAsync(Super, HttpMethod.Delete, url);
        await RefusedAsync(GentsAdmin, HttpMethod.Get, url, null, HttpStatusCode.NotFound, NotFound);
        Assert.That(await MembershipTestKit.CountAsync("platform.made_report_versions"), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R22_03_a_coordinator_opens_and_copies_a_shared_report_and_changes_or_removes_none_of_it()
    {
        var url = await SaveAsync(Super, Low, shared: true);

        await GetAsync(Coordinator, url);
        await GetAsync(Coordinator, url + "/definition");
        foreach (var (method, path, body) in new (HttpMethod, string, string?)[]
        {
            (HttpMethod.Put, url, Low), (HttpMethod.Put, url + "/sharing", """{"shared":false}"""), (HttpMethod.Delete, url, null),
        })
        {
            await RefusedAsync(Coordinator, method, path, body, HttpStatusCode.Forbidden, NotAllowed);
            Assert.That((await kit.SendUnsignedAsync(method, path, body)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), path);
        }

        foreach (var (method, path, body) in new (HttpMethod, string, string?)[] { (HttpMethod.Post, Route, Low), (HttpMethod.Get, Route + "/figures", null) })
        {
            await RefusedAsync(Plain, method, path, body, HttpStatusCode.Forbidden, NotAllowed);
            Assert.That((await kit.SendUnsignedAsync(method, path, body)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), path);
        }
    }

    [Test]
    public async Task TC_REP_R106_03_a_maker_who_may_no_longer_share_changes_a_report_only_once_it_is_not_shared()
    {
        var url = await SaveAsync(GentsAdmin, Low, shared: true);
        await TestDatabase.ExecuteAsync("delete from access.user_permissions where permission = 'saved-reports:create:all'");

        // What is shared reaches everyone, so changing or naming it is sharing.
        await RefusedAsync(GentsAdmin, HttpMethod.Put, url, ByCity, HttpStatusCode.Forbidden, NotAllowed);
        await RefusedAsync(GentsAdmin, HttpMethod.Put, url + "/short-name", """{"shortName":"weekly"}""", HttpStatusCode.Forbidden, NotAllowed);
        Assert.That((await GetAsync(GentsAdmin, url))["made"]!["canChange"]!.GetValue<bool>(), Is.False);

        await DoneAsync(GentsAdmin, HttpMethod.Put, url + "/sharing", """{"shared":false}""");
        await RefusedAsync(GentsAdmin, HttpMethod.Put, url + "/sharing", """{"shared":true}""", HttpStatusCode.Forbidden, NotAllowed);
        await OkAsync(GentsAdmin, HttpMethod.Put, url, ByCity);
        await DoneAsync(GentsAdmin, HttpMethod.Put, url + "/short-name", """{"shortName":"weekly"}""");
        await DoneAsync(GentsAdmin, HttpMethod.Delete, url);
    }

    [TestCase("""{"title":"By name","columns":["class"],"search":"Alif"}""", "A search is not saved with a report")]
    [TestCase("""{"title":" x ","columns":["class"]}""", "The title needs 3 to 80 characters")]
    [TestCase("""{"columns":["class"]}""", "The title needs 3 to 80 characters")]
    [TestCase("""{"title":"Two\nlines","columns":["class"]}""", "The title needs 3 to 80 characters")]
    [TestCase("""{"title":"Marks","columns":["marks"]}""", "Unknown column: marks")]
    [TestCase("""{"title":"Days","columns":["class"],"days":30}""", "Days must be 7, 28, 90 or 365")]
    public async Task TC_REP_R23_01_what_cannot_be_saved_is_refused_and_nothing_is_kept(string body, string detail)
    {
        await RefusedAsync(Super, HttpMethod.Post, Route, body, HttpStatusCode.UnprocessableEntity, detail);
        Assert.That(await MembershipTestKit.CountAsync("platform.made_reports"), Is.Zero);
    }

    [Test]
    public async Task A_person_keeps_at_most_100_reports()
    {
        await TestDatabase.ExecuteAsync($"insert into platform.made_reports (user_id) select id from identity.users, generate_series(1, 100) where token = {Super}");

        await RefusedAsync(Super, HttpMethod.Post, Route, Low, HttpStatusCode.UnprocessableEntity, "You have 100 reports already. Delete one first.");
        await SaveAsync(GentsAdmin, Low);
    }

    [Test]
    public async Task TC_REP_R66_02_the_file_of_a_made_report_states_its_conditions()
    {
        var url = await SaveAsync(Super, Low);

        var file = await kit.DownloadAsync(Super, url + "/download?format=xlsx");

        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK));
        using var book = file.Workbook();
        Assert.That(
            book.Worksheet(1).CellsUsed().Select(c => c.GetString()),
            Has.Some.StartsWith("Only the classes you may see. Only classes with city Solo. Only rows with Attendance at most 50%. Gender: gents."));
    }

    [Test]
    public async Task TC_REP_R71_03_a_report_with_a_figure_that_is_gone_says_which_and_its_maker_can_still_change_it()
    {
        var url = await SaveAsync(Super, Low);
        await TestDatabase.ExecuteAsync("""update platform.made_report_versions set definition = jsonb_set(definition, '{columns}', '["class","oldFigure"]')""");
        const string gone = "This report can no longer be prepared. Unknown column: oldFigure";

        await RefusedAsync(Super, HttpMethod.Get, url, null, HttpStatusCode.UnprocessableEntity, gone);
        await RefusedAsync(Super, HttpMethod.Get, url + "/download?format=xlsx", null, HttpStatusCode.UnprocessableEntity, gone);
        Assert.That((await GetAsync(Super, url + "/definition"))["definition"]!["columns"]!.ToJsonString(), Is.EqualTo("""["class","oldFigure"]"""));
        await OkAsync(Super, HttpMethod.Put, url, ByCity);
        await GetAsync(Super, url);
    }

    [TestCase("made-0")]
    [TestCase("made-01")]
    [TestCase("made--1")]
    [TestCase("made-1 ")]
    [TestCase("MADE-1")]
    [TestCase("made-99999999999")]
    [TestCase("preview")]
    public async Task A_key_that_is_not_exactly_a_reports_is_none(string key)
    {
        await SaveAsync(Super, Low, shared: true);

        await RefusedAsync(Super, HttpMethod.Get, $"{Route}/{Uri.EscapeDataString(key)}", null, HttpStatusCode.NotFound, NotFound);
    }

    [Test]
    public async Task TC_REP_R72_01_a_completed_account_deletion_removes_private_reports_and_leaves_shared_ones_naming_nobody()
    {
        await TestDeletionKit.ResetAsync();
        using var deletions = new TestDeletionKit(new FakeFirebase());
        await TestDeletionKit.AddAdminAsync();
        var target = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Target, TestDeletionKit.TargetMobile, []);
        var other = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Bystander, TestDeletionKit.BystanderMobile, []);
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        async Task<int> AddAsync(int user, string title, bool shared)
        {
            var (_, id) = await MadeReports.CreateAsync(source, user, title, """{"columns":["class"]}""", 100, CancellationToken.None);
            Assert.That(await MadeReports.ShareAsync(source, id, user, anyShared: false, shared, CancellationToken.None), Is.EqualTo(MadeReportSaving.Saved));
            return id;
        }

        await AddAsync(target, "private", shared: false);
        var kept = await AddAsync(target, "shared", shared: true);
        await AddAsync(other, "others", shared: false);
        var requestId = await TestDeletionKit.AddRequestAsync(TestDeletionKit.Target);

        var reply = await deletions.CompleteAsync(TestDeletionKit.Admin, requestId);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(
            await TestDatabase.ScalarAsync<string>(
                "select string_agg(concat_ws(' ', v.title, coalesce(r.user_id, 0), coalesce(v.changed_by, 0)), ';' order by v.title) from platform.made_reports r join platform.made_report_versions v on v.made_report_id = r.id",
                TestDatabase.OwnerConnection),
            Is.EqualTo($"others {other} {other};shared 0 0"));
        var found = await MadeReports.FindAsync(source, kept, other, CancellationToken.None);
        Assert.That((found!.By, found.MakerId), Is.EqualTo(((string?)null, (int?)null)));

        // A save still on its way when the deletion committed keeps nothing.
        Assert.That((await MadeReports.CreateAsync(source, target, "late", "{}", 100, CancellationToken.None)).Result, Is.EqualTo(MadeReportSaving.NotSaved));
    }
}
