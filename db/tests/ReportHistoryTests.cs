using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NUnit.Framework;
using Tsr.Platform.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// A person's history of runs (issue 621): what is recorded, its routes, latest_questions, and removal. Shares the connector host and helpers of <see cref="ConnectorTests"/>.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string HistoryUrl = "/report-history";
    private const string NoLongerThere = "A report that is no longer there";
    private const string Summary = "/saved-reports/class-summary";

    private static readonly string[] RunParts = ["id", "ranAt", "app", "gender", "level", "country", "city", "search", "from", "to", "datesChosen", "rows"];
    private static readonly string[] EntryOfHistoryParts = ["key", "title", "description", "app", "lastRunAt", "times", "canOpen", "canSave", "needsDays", "last"];

    private async Task<List<JsonNode>> HistoryAsync(int person) => [.. (await RouteAsync(person, HttpMethod.Get, HistoryUrl))["entries"]!.AsArray().Select(e => e!)];

    private async Task<JsonNode> EntryAsync(int person, string key) => (await HistoryAsync(person)).Single(e => Text(e["key"]) == key);

    private async Task<List<JsonNode>> RunsOfAsync(int person, string key) => [.. (await RouteAsync(person, HttpMethod.Get, $"{HistoryUrl}/{key}"))["runs"]!.AsArray().Select(r => r!)];

    private static Task<long> RowsKeptAsync(string where = "true") =>
        TestDatabase.ScalarAsync<long>("select count(*) from platform.report_history where " + where, TestDatabase.OwnerConnection);

    private Task<JsonNode> OpenedAsync(int person, string key, string query = "") => RouteAsync(person, HttpMethod.Get, $"/saved-reports/{key}?opened=1{query}");

    [Test]
    public async Task TC_REP_R161_01_each_run_in_TSR_and_through_an_app_is_in_the_history_once_with_its_filters_dates_rows_and_source()
    {
        var made = await MadeAsync();
        var screen = await RouteAsync(Super, HttpMethod.Get, Summary + "?level=miqdad&search=Alif&from=2026-12-01&to=2026-12-07&gender=1");
        var tool = await AnswerAsync(Super, "run_report", Run("class-summary", ",\"city\":\"solo\""));
        await RouteAsync(Super, HttpMethod.Get, "/saved-reports/" + made);
        await AnswerAsync(Super, "run_report", Run(made));
        var number = await QuestionAsync(Super, """{"columns":["class","held"],"search":"alif"}""");
        var asked = "asked-" + number;
        await RouteAsync(Super, HttpMethod.Get, $"/saved-reports/{asked}?search=alif");
        await AnswerAsync(Super, "run_saved", $$"""{"question":{{number}}}""");

        var entries = await HistoryAsync(Super);
        var summary = await RunsOfAsync(Super, "class-summary");

        Assert.That(entries.Select(e => Text(e["key"])), Is.EqualTo((string[])[asked, made, "class-summary"]));
        Assert.That(entries.Select(e => Text(e["times"])), Is.EqualTo((string[])["3", "2", "2"]));
        foreach (var listed in entries)
        {
            Assert.That((await RunsOfAsync(Super, Text(listed["key"]))).Count.ToString(CultureInfo.InvariantCulture), Is.EqualTo(Text(listed["times"])));
        }

        Assert.That(entries[0].AsObject().Select(p => p.Key), Is.EquivalentTo(EntryOfHistoryParts));
        Assert.That(summary[0].AsObject().Select(p => p.Key), Is.EquivalentTo(RunParts));
        var (byApp, inTsr) = (summary[0], summary[1]);
        Assert.That(
            (Text(inTsr["app"]), Text(inTsr["gender"]), Text(inTsr["level"]), Text(inTsr["search"]), Text(inTsr["from"]), Text(inTsr["to"]), Text(inTsr["datesChosen"]), Text(inTsr["country"]), Text(inTsr["city"])),
            Is.EqualTo(("-", "1", "MIQDAD", "Alif", "2026-12-01", "2026-12-07", "true", "-", "-")));
        Assert.That(inTsr["rows"]!.GetValue<int>(), Is.EqualTo(screen["rows"]!.AsArray().Count));
        Assert.That((Text(byApp["app"]), Text(byApp["city"]), Text(byApp["datesChosen"])), Is.EqualTo(("Claude Code", "Solo", "false")));
        Assert.That((Text(byApp["from"]), Text(byApp["to"])), Is.EqualTo((Text(tool["period"]!["from"]), Text(tool["period"]!["to"]))));
        Assert.That(byApp["rows"]!.GetValue<int>(), Is.EqualTo(tool["rows"]!.AsArray().Count));
        Assert.That(Text(inTsr["ranAt"]), Does.Match(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$"));
        var entry = await EntryAsync(Super, "class-summary");
        Assert.That(entry["last"]!.ToJsonString(), Is.EqualTo(byApp.ToJsonString()));
        Assert.That((Text(entry["canOpen"]), Text(entry["canSave"]), Text(entry["needsDays"]), Text(entry["app"])), Is.EqualTo(("true", "false", "false", "Claude Code")));
    }

    [Test]
    public async Task TC_REP_R161_02_previews_downloads_figures_refusals_later_parts_and_questions_about_a_student_are_not_runs()
    {
        await RouteAsync(Super, HttpMethod.Post, "/saved-reports/preview", """{"columns":["class"]}""");
        await kit.DownloadAsync(Super, Summary + "/download?format=xlsx");
        await RouteAsync(Super, HttpMethod.Get, Summary + "/rows/98601?figure=held");
        await RouteAsync(Super, HttpMethod.Get, Summary + "?level=nowhere", status: HttpStatusCode.UnprocessableEntity);
        await AnswerAsync(Super, "open_figure", Open("class-summary", 98601, "held"));
        await AnswerAsync(Super, "run_report", Run("class-summary", ",\"offset\":200"));
        await AnswerAsync(Super, "ask", """{"columns":["class"],"offset":200}""");
        await AnswerAsync(Super, "list_reports");
        await AnswerAsync(Super, "save_question", """{"shortName":"not-run","columns":["class"]}""");
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        var student = (await MadeReports.KeepQuestionAsync(
            source, await UserIdAsync(Super), App, """{"student":900001,"classId":98601,"parts":["attendance"]}""", null, null, null, clock.Now, CancellationToken.None))!.Value;
        await CallAsync(Super, "run_saved", $$"""{"question":{{student}}}""");

        Assert.That(await RowsKeptAsync(), Is.Zero);
        var entry = (await HistoryAsync(Super)).Single();
        Assert.That(
            (Text(entry["key"]), Text(entry["canOpen"]), Text(entry["canSave"]), Text(entry["times"]), Text(entry["last"])),
            Is.EqualTo(("asked-" + student, "false", "false", "1", "-")));
        Assert.That(await RunsOfAsync(Super, "asked-" + student), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R162_01_a_run_started_again_is_added_to_the_same_entry_and_the_count_agrees()
    {
        var number = await QuestionAsync(Super, """{"columns":["class","held"]}""");
        foreach (var key in new[] { "class-summary", "asked-" + number })
        {
            for (var i = 0; i < 4; i++)
            {
                await OpenedAsync(Super, key);
            }
        }

        await QuestionAsync(Super, """{"columns":["class","held"]}""");

        Assert.That((await RunsOfAsync(Super, "class-summary")).Count, Is.EqualTo(4));
        Assert.That(Text((await EntryAsync(Super, "class-summary"))["times"]), Is.EqualTo("4"));
        // Asked twice and opened four times: the count and the last date are the question's.
        Assert.That((await RunsOfAsync(Super, "asked-" + number)).Count, Is.EqualTo(6));
        Assert.That(Text((await EntryAsync(Super, "asked-" + number))["times"]), Is.EqualTo("6"));
        Assert.That(Text((await RouteAsync(Super, HttpMethod.Get, Questions))["questions"]![0]!["times"]), Is.EqualTo("6"));
    }

    [Test]
    public async Task TC_REP_R163_01_a_run_holds_its_filters_and_the_number_of_rows_and_never_the_rows()
    {
        var columns = await TestDatabase.ScalarAsync<string>(
            "select string_agg(column_name, ' ' order by ordinal_position) from information_schema.columns where table_schema = 'platform' and table_name = 'report_history'",
            TestDatabase.OwnerConnection);

        Assert.That(columns, Is.EqualTo("id user_id report_key gender level country city search from_date to_date dates_chosen rows app ran_at"));
    }

    [Test]
    public async Task TC_REP_R164_01_a_past_run_opened_again_answers_within_what_the_person_may_see_today()
    {
        var then = await OpenedAsync(Coordinator, "class-summary");
        var past = (await RunsOfAsync(Coordinator, "class-summary")).Single();
        await TestDatabase.ExecuteAsync("update access.class_access_rule_conditions set value = 'Else' where rule_id = 1");
        using var later = Kit(clock);

        var now = (await later.SendAsync(Coordinator, HttpMethod.Get, Summary + "?opened=1")).Json!;

        Assert.That(past["rows"]!.GetValue<int>(), Is.EqualTo(then["rows"]!.AsArray().Count));
        Assert.That(now["rows"]!.ToJsonString(), Is.Not.EqualTo(then["rows"]!.ToJsonString()));
        Assert.That(ClassCodes(now), Does.Not.Contain("WK-1").And.Contain("WK-4"));
    }

    [Test]
    public async Task TC_REP_R165_01_the_usual_period_moves_with_today_and_chosen_dates_stay()
    {
        var made = await SavedKeyAsync(Super, """{"title":"Last week","columns":["class","held"],"days":7}""");
        await OpenedAsync(Super, made);
        await OpenedAsync(Super, "class-summary");
        await OpenedAsync(Super, "forms-late", "&from=2026-12-01&to=2026-12-07");
        var runs = new Dictionary<string, JsonNode>();
        foreach (var key in new[] { made, "class-summary", "forms-late" })
        {
            runs[key] = (await RunsOfAsync(Super, key)).Single();
        }

        clock.Now += TimeSpan.FromDays(7);

        foreach (var (key, run) in runs)
        {
            var chosen = run["datesChosen"]!.GetValue<bool>();
            var again = await OpenedAsync(Super, key, chosen ? $"&from={Text(run["from"])}&to={Text(run["to"])}" : "");
            var moved = DateOnly.ParseExact(Text(run["from"]), "yyyy-MM-dd", null).AddDays(chosen ? 0 : 7);
            Assert.That(Text(again["filters"]!["period"]!["from"]), Is.EqualTo(Iso(moved)), key);
        }

        Assert.That(runs.Values.Select(r => Text(r["datesChosen"])), Is.EqualTo((string[])["false", "false", "true"]));
    }

    [Test]
    public async Task TC_REP_R167_01_filters_still_being_changed_keep_one_run_the_last_one()
    {
        await OpenedAsync(Super, "class-summary");
        foreach (var query in new[] { "?level=miqdad", "?level=abuzar", "?search=alif" })
        {
            clock.Now += TimeSpan.FromSeconds(20);
            await RouteAsync(Super, HttpMethod.Get, Summary + query);
        }

        var one = (await RunsOfAsync(Super, "class-summary")).Single();
        Assert.That((Text(one["search"]), Text(one["level"])), Is.EqualTo(("alif", "-")));

        // A search in other capitals is another filter.
        await RouteAsync(Super, HttpMethod.Get, Summary + "?search=Alif");
        Assert.That(Text((await RunsOfAsync(Super, "class-summary")).Single()["search"]), Is.EqualTo("Alif"));

        // The same filters again are a new run.
        await RouteAsync(Super, HttpMethod.Get, Summary + "?search=Alif");
        Assert.That(await RowsKeptAsync(), Is.EqualTo(2));

        // A change after more than a minute is a new run.
        clock.Now += TimeSpan.FromSeconds(61);
        await RouteAsync(Super, HttpMethod.Get, Summary + "?level=miqdad");
        Assert.That(await RowsKeptAsync(), Is.EqualTo(3));

        // Chosen dates are a filter too.
        await RouteAsync(Super, HttpMethod.Get, Summary + "?level=miqdad&from=2026-12-01&to=2026-12-07");
        Assert.That(await RowsKeptAsync(), Is.EqualTo(3));

        // Runs through an AI app are never merged, and a run in TSR after one is new.
        await AnswerAsync(Super, "run_report", Run("class-summary", ",\"level\":\"miqdad\""));
        await AnswerAsync(Super, "run_report", Run("class-summary", ",\"level\":\"abuzar\""));
        await RouteAsync(Super, HttpMethod.Get, Summary);
        Assert.That(await RowsKeptAsync(), Is.EqualTo(6));
    }

    [Test]
    public async Task TC_REP_R167_02_two_past_runs_opened_within_a_minute_are_two_runs()
    {
        await OpenedAsync(Super, "class-summary", "&level=miqdad");
        await OpenedAsync(Super, "class-summary", "&level=abuzar");

        Assert.That((await RunsOfAsync(Super, "class-summary")).Select(r => Text(r["level"])), Is.EqualTo((string[])["ABUZAR", "MIQDAD"]));
    }

    [Test]
    public async Task TC_REP_R167_03_a_replaced_run_of_a_question_does_not_raise_its_count()
    {
        var key = "asked-" + await QuestionAsync(Super, """{"columns":["class","held"]}""");
        await OpenedAsync(Super, key);

        await RouteAsync(Super, HttpMethod.Get, $"/saved-reports/{key}?level=miqdad");

        Assert.That((await RunsOfAsync(Super, key)).Count, Is.EqualTo(2));
        Assert.That(Text((await EntryAsync(Super, key))["times"]), Is.EqualTo("2"));
    }

    [Test]
    public async Task TC_REP_R167_04_two_runs_at_once_keep_the_right_rows()
    {
        await Task.WhenAll(OpenedAsync(Super, "class-summary", "&level=miqdad"), OpenedAsync(Super, "class-summary", "&level=abuzar"));
        Assert.That((await RunsOfAsync(Super, "class-summary")).Select(r => Text(r["level"])), Is.EquivalentTo((string[])["MIQDAD", "ABUZAR"]));

        clock.Now += TimeSpan.FromMinutes(2);
        await Task.WhenAll(RouteAsync(Super, HttpMethod.Get, Summary + "?level=salman"), RouteAsync(Super, HttpMethod.Get, Summary + "?level=bilal"));
        Assert.That(await RowsKeptAsync(), Is.EqualTo(3));
    }

    [Test]
    public async Task TC_REP_R168_01_only_the_person_sees_and_removes_their_history()
    {
        var number = await QuestionAsync(Super, """{"columns":["class","held"]}""");
        var asked = "asked-" + number;
        await OpenedAsync(Super, asked);
        await OpenedAsync(Super, "class-summary");
        await OpenedAsync(Super, "class-summary");
        var run = Text((await RunsOfAsync(Super, "class-summary"))[0]["id"]);

        Assert.That(await HistoryAsync(GentsAdmin), Is.Empty);
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Get, HistoryUrl + "/class-summary", null, HttpStatusCode.NotFound, "Report not found");
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Delete, HistoryUrl + "/class-summary", null, HttpStatusCode.NotFound, "Report not found");
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Delete, HistoryUrl + "/" + asked, null, HttpStatusCode.NotFound, "Report not found");
        await RefusedRouteAsync(GentsAdmin, HttpMethod.Delete, $"{HistoryUrl}/class-summary/runs/{run}", null, HttpStatusCode.NotFound, "Run not found");
        await RefusedRouteAsync(Super, HttpMethod.Delete, $"{HistoryUrl}/{asked}/runs/{run}", null, HttpStatusCode.NotFound, "Run not found");
        await RefusedRouteAsync(Super, HttpMethod.Delete, HistoryUrl + "/class-summary/runs/x", null, HttpStatusCode.NotFound, "Run not found");
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, HistoryUrl)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        await RefusedRouteAsync(Plain, HttpMethod.Get, HistoryUrl, null, HttpStatusCode.Forbidden, Refused);
        await RefusedRouteAsync(Super, HttpMethod.Get, HistoryUrl + "?count=201", null, HttpStatusCode.UnprocessableEntity, "Count must be a number from 1 to 200");
        await RefusedRouteAsync(Super, HttpMethod.Get, HistoryUrl + "/class-summary?count=0", null, HttpStatusCode.UnprocessableEntity, "Count must be a number from 1 to 200");

        await DoneAsync(Super, HttpMethod.Delete, $"{HistoryUrl}/class-summary/runs/{run}");
        Assert.That(Text((await EntryAsync(Super, "class-summary"))["times"]), Is.EqualTo("1"));
        await DoneAsync(Super, HttpMethod.Delete, $"{HistoryUrl}/class-summary/runs/{Text((await RunsOfAsync(Super, "class-summary"))[0]["id"])}");
        Assert.That((await HistoryAsync(Super)).Select(e => Text(e["key"])), Is.EqualTo((string[])[asked]));
        await DoneAsync(Super, HttpMethod.Delete, HistoryUrl + "/" + asked);
        Assert.That((await HistoryAsync(Super), await RowsKeptAsync(), await MembershipTestKit.CountAsync("platform.report_questions")), Is.EqualTo((new List<JsonNode>(), 0L, 0L)));
    }

    [Test]
    public async Task TC_REP_R168_02_removing_a_question_or_a_report_removes_its_runs()
    {
        var number = await QuestionAsync(Super, """{"columns":["class","held"]}""");
        var made = await MadeAsync(shared: false);
        await OpenedAsync(Super, made);
        await OpenedAsync(Super, "class-summary");

        await DoneAsync(Super, HttpMethod.Delete, $"{Questions}/asked-{number}");
        await DoneAsync(Super, HttpMethod.Delete, "/saved-reports/" + made);

        Assert.That((await HistoryAsync(Super)).Select(e => Text(e["key"])), Is.EqualTo((string[])["class-summary"]));
        Assert.That(await RowsKeptAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R168_04_a_run_still_being_written_does_not_outlive_its_report()
    {
        var made = await MadeAsync(shared: false);
        await DoneAsync(Super, HttpMethod.Delete, "/saved-reports/" + made);

        await using var source = NpgsqlDataSource.Create(TestDatabase.OwnerConnection);
        await ReportHistory.RecordAsync(
            Context(source), await UserIdAsync(Super), new ReportHistoryRun(made, 1, null, null, null, "sm", null, null, false, 1, null), clock.Now, CancellationToken.None);

        Assert.That(await RowsKeptAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R163_02_a_search_longer_than_100_letters_is_answered_and_not_kept()
    {
        await OpenedAsync(Super, "class-summary", "&search=" + new string('a', 101));
        Assert.That(await RowsKeptAsync(), Is.Zero);

        await OpenedAsync(Super, "class-summary", "&search=" + new string('a', 100));
        Assert.That(await RowsKeptAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R168_03_account_deletion_removes_the_persons_history_and_no_others()
    {
        await TestDeletionKit.ResetAsync();
        using var deletions = new TestDeletionKit(new FakeFirebase());
        await TestDeletionKit.AddAdminAsync();
        var target = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Target, TestDeletionKit.TargetMobile, []);
        var other = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Bystander, TestDeletionKit.BystanderMobile, []);
        var run = new ReportHistoryRun("class-summary", 1, null, null, null, "alif", null, null, DatesChosen: false, Rows: 3, App: null);
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        foreach (var user in new[] { target, other })
        {
            await ReportHistory.RecordAsync(Context(source), user, run, clock.Now, CancellationToken.None);
        }

        var requestId = await TestDeletionKit.AddRequestAsync(TestDeletionKit.Target);
        var reply = await deletions.CompleteAsync(TestDeletionKit.Admin, requestId);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That((await RowsKeptAsync($"user_id = {target}"), await RowsKeptAsync($"user_id = {other}")), Is.EqualTo((0L, 1L)));
        // A run still on its way when the deletion committed is not kept.
        await ReportHistory.RecordAsync(Context(source), target, run, clock.Now, CancellationToken.None);
        Assert.That(await RowsKeptAsync($"user_id = {target}"), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R169_01_an_app_lists_the_history_and_runs_any_entry_again()
    {
        var made = await MadeAsync();
        var theirs = await OpenedAsync(Coordinator, made);
        await OpenedAsync(Coordinator, "class-summary", "&level=miqdad&from=2026-12-01&to=2026-12-07");
        var number = await QuestionAsync(Coordinator, """{"columns":["class","held"]}""");

        var latest = (await AnswerAsync(Coordinator, "latest_questions"))["questions"]!.AsArray();
        var summary = latest.Single(q => Text(q!["key"]) == "class-summary")!;
        var last = summary["last"]!;
        var again = await AnswerAsync(
            Coordinator, "run_report", Run("class-summary", $",\"level\":\"{Text(last["level"])}\",\"from\":\"{Text(last["from"])}\",\"to\":\"{Text(last["to"])}\""));
        var runs = (await AnswerAsync(Coordinator, "latest_questions", """{"key":"class-summary"}"""))["runs"]!.AsArray();

        Assert.That(latest.Select(q => Text(q!["key"])), Is.EqualTo((string[])["asked-" + number, "class-summary", made]));
        Assert.That(Text(latest[0]!["question"]), Is.EqualTo(Text(JsonValue.Create(number))));
        Assert.That((summary.AsObject().ContainsKey("question"), Text(summary["canOpen"]), Text(summary["from"]), Text(summary["times"])), Is.EqualTo((false, "true", "2026-12-01", "1")));
        Assert.That(Text(summary["askedAt"]), Is.EqualTo(Text(last["ranAt"])));
        Assert.That(again["totalRows"]!.GetValue<int>(), Is.EqualTo(last["rows"]!.GetValue<int>()));
        Assert.That(runs, Has.Count.EqualTo(2));
        var shared = latest.Single(q => Text(q!["key"]) == made)!;
        Assert.That((Text(shared["description"]), shared["from"]), Is.EqualTo(("Shared by staff", (JsonNode?)null)));
        Assert.That(shared.ToJsonString(), Does.Not.Contain("Wk Super"));
        Assert.That(Text((await EntryAsync(Coordinator, made))["description"]), Is.EqualTo(Text(theirs["description"])));
        Assert.That(await RefusalAsync(Coordinator, "latest_questions", """{"key":"weekly"}"""), Is.EqualTo("Report not found"));
    }

    [Test]
    public async Task TC_REP_R170_01_a_report_that_is_gone_shows_no_old_title_and_gives_no_figures()
    {
        await GrantSharingAsync(Coordinator);
        var theirs = await SavedKeyAsync(Coordinator, """{"title":"Old secret title","columns":["class","held"]}""");
        await ShareAsync(Coordinator, theirs);
        await OpenedAsync(Coordinator, theirs);
        await OpenedAsync(GentsAdmin, theirs);

        await DoneAsync(Super, HttpMethod.Delete, "/saved-reports/" + theirs);

        var entry = await EntryAsync(GentsAdmin, theirs);
        Assert.That((Text(entry["title"]), Text(entry["canOpen"]), Text(entry["description"]), Text(entry["times"])), Is.EqualTo((NoLongerThere, "false", "", "1")));
        var runs = await RouteAsync(GentsAdmin, HttpMethod.Get, $"{HistoryUrl}/{theirs}");
        Assert.That((Text(runs["title"]), Text(runs["canOpen"])), Is.EqualTo((NoLongerThere, "false")));
        Assert.That(await HistoryAsync(Coordinator), Is.Empty);
        await RouteAsync(GentsAdmin, HttpMethod.Get, "/saved-reports/" + theirs, status: HttpStatusCode.NotFound);
        Assert.That((await AnswerAsync(GentsAdmin, "latest_questions")).ToJsonString(), Does.Contain(NoLongerThere).And.Not.Contain("Old secret title"));
    }

    [Test]
    public async Task TC_REP_R170_02_a_report_with_a_figure_there_no_longer_is_keeps_its_title_and_cannot_be_opened()
    {
        var key = await SavedKeyAsync(Super, """{"title":"Still mine","columns":["class","held"]}""");
        await OpenedAsync(Super, key);
        await TestDatabase.ExecuteAsync("""update platform.made_report_versions set definition = '{"columns":["class","gone"]}'""");

        var entry = await EntryAsync(Super, key);

        Assert.That((Text(entry["title"]), Text(entry["canOpen"])), Is.EqualTo(("Still mine", "false")));
    }

    [Test]
    public async Task TC_REP_R171_01_a_history_that_cannot_be_written_does_not_stop_the_report()
    {
        await TestDatabase.ExecuteAsync("alter table platform.report_history add constraint no_write check (false) not valid");
        try
        {
            await OpenedAsync(Super, "class-summary");
            await AnswerAsync(Super, "run_report", Run("class-summary"));
            Assert.That((await AnswerAsync(Super, "ask", """{"columns":["class"]}""")).AsObject().ContainsKey("question"), Is.True);
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.report_history drop constraint no_write");
        }

        Assert.That(await RowsKeptAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R171_02_a_report_does_not_wait_long_for_the_persons_lock()
    {
        var user = await UserIdAsync(Super);
        await using var source = NpgsqlDataSource.Create(TestDatabase.OwnerConnection);
        await using var connection = await source.OpenConnectionAsync();
        await using var held = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand($"select pg_advisory_xact_lock(7400003, {user})", connection, held))
        {
            await command.ExecuteNonQueryAsync();
        }

        await OpenedAsync(Super, "class-summary");

        Assert.That(await RowsKeptAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R171_03_a_question_that_cannot_be_kept_still_answers_without_its_number()
    {
        await TestDatabase.ExecuteAsync("alter table platform.report_questions add constraint no_write check (false) not valid");
        try
        {
            var answer = await AnswerAsync(Super, "ask", """{"columns":["class"]}""");

            Assert.That((answer.AsObject().ContainsKey("question"), answer["rows"]!.AsArray().Count > 0), Is.EqualTo((false, true)));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.report_questions drop constraint no_write");
        }

        Assert.That(await RowsKeptAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R165_02_a_question_kept_with_no_run_holds_its_search_and_dates_in_last()
    {
        var number = await QuestionAsync(Super, """{"columns":["class","held"],"search":"alif","from":"2026-11-01","to":"2026-11-30","gender":1}""");
        await TestDatabase.ExecuteAsync("delete from platform.report_history");

        var entry = await EntryAsync(Super, "asked-" + number);
        var last = entry["last"]!;

        Assert.That(last.AsObject().Select(p => p.Key), Is.EquivalentTo(RunParts));
        Assert.That(
            (Text(last["id"]), Text(last["rows"]), Text(last["search"]), Text(last["from"]), Text(last["to"]), Text(last["datesChosen"]), Text(last["gender"]), Text(last["app"])),
            Is.EqualTo(("-", "-", "alif", "2026-11-01", "2026-11-30", "true", "1", "Claude Code")));
        Assert.That((Text(entry["needsDays"]), Text(entry["canSave"]), Text(entry["lastRunAt"])), Is.EqualTo(("true", "false", Text(last["ranAt"]))));
        Assert.That(await RunsOfAsync(Super, "asked-" + number), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R166_01_my_reports_say_when_each_was_last_run_and_how_often()
    {
        var mine = await SavedKeyAsync(Super, Named("counted"));
        var never = await SavedKeyAsync(Super, Named("never"));
        await ShareAsync(Coordinator, await SharedByCoordinatorAsync());
        await OpenedAsync(Super, mine);
        clock.Now += TimeSpan.FromDays(1);
        await OpenedAsync(Super, mine);

        var entries = Entries(await RouteAsync(Super, HttpMethod.Get, "/saved-reports"));
        JsonNode Of(string key) => entries.Single(e => Text(e["key"]) == key);

        Assert.That((Text(Of(mine)["times"]), Text(Of(mine)["lastRunAt"])), Is.EqualTo(("2", "2026-12-17T10:00:00Z")));
        Assert.That((Text(Of(never)["times"]), Of(never).AsObject().ContainsKey("lastRunAt"), Of(never)["lastRunAt"]), Is.EqualTo(("0", true, (JsonNode?)null)));
        foreach (var other in entries.Where(e => Text(e["key"]) != mine && Text(e["key"]) != never))
        {
            Assert.That(other.AsObject().Select(p => p.Key), Does.Not.Contain("times").And.Not.Contain("lastRunAt"), other.ToJsonString());
        }

        Assert.That((await AnswerAsync(Super, "list_reports")).ToJsonString(), Does.Not.Contain("lastRunAt").And.Not.Contain("\"times\""));
    }

    private async Task<string> SharedByCoordinatorAsync()
    {
        await GrantSharingAsync(Coordinator);
        return await SavedKeyAsync(Coordinator, Named("another"));
    }

    private static Task<int> UserIdAsync(int token) => TestDatabase.ScalarAsync<int>($"select id from identity.users where token = {token}", TestDatabase.OwnerConnection);

    private static DefaultHttpContext Context(NpgsqlDataSource source) => new()
    {
        RequestServices = new ServiceCollection().AddSingleton(source).AddLogging().BuildServiceProvider(),
    };
}
