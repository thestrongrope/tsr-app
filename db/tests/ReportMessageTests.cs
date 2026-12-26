using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The WhatsApp button of the saved reports (issue 458), through the API as the limited role on <see cref="SavedWeeklyWorld"/>: the text shown, who may get the teacher's number, the record of each opening, the hourly limit and account deletion.
/// </summary>
public sealed class ReportMessageTests
{
    private const string Today = "2026-12-16";
    private const string Number = "+919800000001";
    private const string Digits = "9800000001";
    private const string NotAvailable = "This teacher's number is not available to you";
    private const string TooMany = "You have opened 60 messages in the last hour. Please try again later.";
    private const string Gone = "This message can no longer be opened.";

    private static readonly string[] Six = ["forms-not-filled", "forms-late", "classes-not-held", "subjects-not-taught", "low-attendance", "pending-work"];

    private readonly ClaimKit.CapturedLogs logs = new();
    private FixedClock clock = null!;
    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start()
    {
        clock = new FixedClock(At(Today));
        kit = Kit(clock, services => services.AddSingleton<ILoggerProvider>(logs));
    }

    [OneTimeTearDown]
    public void Stop()
    {
        kit.Dispose();
        logs.Dispose();
    }

    [SetUp]
    public async Task SetUpAsync()
    {
        await TestDatabase.ExecuteAsync("truncate platform.report_messages restart identity");
        await SeedAsync(Today);
    }

    // ---- helpers ----

    private static string Route(string key, int classId) => $"/saved-reports/{key}/rows/{classId}/message";

    private static string Body(bool open, int gender = 1) => $$"""{"gender": {{gender}}, "open": {{(open ? "true" : "false")}}}""";

    private Task<MembershipTestKit.RawReply> SendAsync(int caller, string key, int classId, bool open, int gender = 1) =>
        kit.SendRawAsync(caller, HttpMethod.Post, Route(key, classId), Body(open, gender));

    private async Task<JsonObject> MessageAsync(int caller, string key, int classId, bool open, int gender = 1)
    {
        var reply = await SendAsync(caller, key, classId, open, gender);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), key + " " + reply.Body);
        Assert.That(reply.CacheControl, Is.EqualTo("no-store"));
        return JsonNode.Parse(reply.Body)!.AsObject();
    }

    private async Task RefusedAsync(int caller, string key, int classId, bool open, HttpStatusCode status, string detail)
    {
        var reply = await SendAsync(caller, key, classId, open);
        Assert.That((reply.Status, JsonNode.Parse(reply.Body)?["detail"]?.GetValue<string>()), Is.EqualTo((status, detail)), $"{key} {classId} {reply.Body}");
        Assert.That(reply.Body, Does.Not.Contain(Digits));
    }

    private async Task<JsonNode> ReportAsync(int caller, string key)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, "/saved-reports/" + key);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), key + " " + reply.Body);
        return reply.Json!;
    }

    private async Task<JsonNode> RowMessageAsync(int caller, string key, int classId) =>
        (await ReportAsync(caller, key))["rows"]!.AsArray().Single(r => r!["id"]!.GetValue<int>() == classId)!["message"]!;

    private static Task<long> RecordsAsync(string where = "true") => MembershipTestKit.CountAsync("platform.report_messages", where);

    private static Task<int> UserIdAsync(int token) => TestDatabase.ScalarAsync<int>($"select min(id) from identity.users where token = {token}", TestDatabase.OwnerConnection);

    private static string Message(string code, params string[] lines) => $"Salaamun Alaikum\n\nClass Number: {code}\n{string.Join('\n', lines)}\n\nTSR CC Team";

    // ---- TC-REP-R24-01: the texts ----

    [TestCase("forms-not-filled", 98602, "WK-2", "Pending C Form(s): 1")]
    [TestCase("classes-not-held", 98603, "WK-3", "No class for 3 weeks")]
    [TestCase("subjects-not-taught", 98605, "WK-5", "Arabic not taught for 3 weeks\nAqaed not taught for 2 weeks")]
    [TestCase("low-attendance", 98606, "WK-6", "Attendance 33%")]
    [TestCase("forms-late", 98611, "WK-11", "C Form(s) filled more than 3 days after class: 2")]
    public async Task TC_REP_R24_01_the_text_of_each_report_is_the_fixed_one(string key, int classId, string code, string lines)
    {
        var shown = await MessageAsync(Super, key, classId, open: false);

        Assert.That(shown.Select(p => p.Key), Is.EqualTo((string[])["text"]));
        Assert.That(shown["text"]!.GetValue<string>(), Is.EqualTo(Message(code, lines)));
    }

    [Test]
    public async Task TC_REP_R24_01_pending_work_sends_the_pending_reminder_of_that_class_only()
    {
        var dates = await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/pending-work/rows/98601?figure=notFilled");
        var date = DateOnly.ParseExact(dates.Json!["rows"]![0]!["cells"]![0]!.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture);

        var shown = await MessageAsync(Super, "pending-work", 98601, open: false);

        Assert.That(shown["text"]!.GetValue<string>(), Is.EqualTo(Message("WK-1", "Pending C Form(s): 1", date.ToString("d MMM", CultureInfo.InvariantCulture), "Pending MCQ(s): 1")));
    }

    [Test]
    public async Task TC_REP_R24_01_the_message_counts_the_period_the_reader_chose()
    {
        var behind = await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/forms-late/rows/98611?figure=late");
        var day = behind.Json!["rows"]!.AsArray().Select(r => r!["cells"]![0]!.GetValue<string>()).Order(StringComparer.Ordinal).First();

        var reply = await kit.SendRawAsync(Super, HttpMethod.Post, Route("forms-late", 98611), $$"""{"open": false, "from": "{{day}}", "to": "{{day}}"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(JsonNode.Parse(reply.Body)!["text"]!.GetValue<string>(), Is.EqualTo(Message("WK-11", "C Form(s) filled more than 3 days after class: 1")));
    }

    [Test]
    public async Task TC_REP_R25_01_a_ladies_class_is_found_only_when_ladies_are_asked_for()
    {
        var shown = await MessageAsync(Super, "classes-not-held", 98608, open: false, gender: 2);

        Assert.That(shown["text"]!.GetValue<string>(), Is.EqualTo(Message("WK-L-8", "No class for 4 weeks")));
        await RefusedAsync(Super, "classes-not-held", 98608, open: true, HttpStatusCode.NotFound, "Class not found");
    }

    // ---- TC-REP-R25-01: only a class in the reader's report now ----

    [TestCase(Coordinator, "classes-not-held", "98603")]
    [TestCase(Super, "forms-not-filled", "98601")]
    [TestCase(Super, "forms-not-filled", "0")]
    [TestCase(Super, "forms-not-filled", "abc")]
    public async Task TC_REP_R25_01_a_class_out_of_reach_or_not_listed_is_not_found_and_gives_nothing(int reader, string key, string id)
    {
        var reply = await kit.SendRawAsync(reader, HttpMethod.Post, $"/saved-reports/{key}/rows/{id}/message", Body(open: true));

        Assert.That((reply.Status, JsonNode.Parse(reply.Body)!["detail"]!.GetValue<string>()), Is.EqualTo((HttpStatusCode.NotFound, "Class not found")));
        Assert.That(await RecordsAsync(), Is.Zero);
    }

    [Test]
    public async Task The_refusals_before_the_class_are_those_of_the_report()
    {
        var unsigned = await kit.SendUnsignedAsync(HttpMethod.Post, Route("forms-not-filled", 98602), Body(open: true));
        Assert.That(unsigned.Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        await RefusedAsync(Super, "mcq-adherence", 98601, open: true, HttpStatusCode.NotFound, "Report not found");
        await RefusedAsync(Super, "nope", 98601, open: true, HttpStatusCode.NotFound, "Report not found");
        await RefusedAsync(Plain, "forms-not-filled", 98602, open: true, HttpStatusCode.Forbidden, "You do not have permission to do that");
        var dates = await kit.SendRawAsync(Super, HttpMethod.Post, Route("forms-late", 98611), """{"open": true, "from": "2026-12-01"}""");
        Assert.That(dates.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), dates.Body);
        var list = await kit.SendRawAsync(Super, HttpMethod.Post, Route("forms-late", 98611), "5");
        Assert.That(list.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), list.Body);
        Assert.That(await RecordsAsync(), Is.Zero);
    }

    // ---- TC-REP-R28: the number ----

    [TestCase("929113", "a ladies member teaching a gents class")]
    [TestCase("null", "no teacher on record")]
    public async Task TC_REP_R28_01_a_number_the_reader_may_not_see_is_no_button_and_403(string teacher, string what)
    {
        await TestDatabase.ExecuteAsync($"update classes.classes set teacher = {teacher} where id = 98602");

        var row = await RowMessageAsync(Coordinator, "forms-not-filled", 98602);

        Assert.That(row["canOpen"]!.GetValue<bool>(), Is.False, what);
        await RefusedAsync(Coordinator, "forms-not-filled", 98602, open: false, HttpStatusCode.Forbidden, NotAvailable);
        await RefusedAsync(Coordinator, "forms-not-filled", 98602, open: true, HttpStatusCode.Forbidden, NotAvailable);
        Assert.That(await RecordsAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R28_01_a_teacher_with_no_number_that_can_be_dialled_has_no_button()
    {
        await TestDatabase.ExecuteAsync($"update membership.member_profiles set mobile = '' where user_id = {await UserIdAsync(TeacherBa)}");

        Assert.That((await RowMessageAsync(Super, "forms-not-filled", 98602))["canOpen"]!.GetValue<bool>(), Is.False);
        await RefusedAsync(Super, "forms-not-filled", 98602, open: true, HttpStatusCode.Forbidden, NotAvailable);
    }

    // Visibility is decided by one account's gender and the number taken from another's: with two accounts no number is given, whoever asks.
    [TestCase("1")]
    [TestCase("2")]
    public async Task TC_REP_R28_03_a_teacher_number_held_by_two_accounts_gives_no_number(string otherGender)
    {
        var other = await TestDatabase.ScalarAsync<int>(
            $"insert into identity.users (token, email) values ({TeacherBa}, 'second.{TeacherBa}@example.invalid') returning id", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync($"insert into membership.member_profiles (user_id, name, gender, mobile, country) values ({other}, 'Wk Second', '{otherGender}', '9800000002', 'India')");

        var report = await ReportAsync(Super, "forms-not-filled");

        Assert.That(report["rows"]!.AsArray().Count(r => r!["id"]!.GetValue<int>() == 98602), Is.EqualTo(1));
        Assert.That((await RowMessageAsync(Super, "forms-not-filled", 98602))["canOpen"]!.GetValue<bool>(), Is.False);
        await RefusedAsync(Super, "forms-not-filled", 98602, open: true, HttpStatusCode.Forbidden, NotAvailable);
        Assert.That(await RecordsAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R28_04_every_reader_gets_the_button_exactly_where_This_Week_shows_the_number()
    {
        var offered = 0;
        foreach (var reader in Readers)
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var review = (await kit.SendAsync(reader, HttpMethod.Get, "/reports/this-week?gender=" + gender)).Json!;
                var report = (await kit.SendAsync(reader, HttpMethod.Get, "/saved-reports/forms-not-filled?gender=" + gender)).Json!;
                var shown = review["stages"]!["cform"]!.AsArray().Select(r => (r!["classId"]!.GetValue<int>(), r["teacherMobile"] is not null));
                var buttons = report["rows"]!.AsArray().Select(r => (r!["id"]!.GetValue<int>(), r["message"]!["canOpen"]!.GetValue<bool>()));

                Assert.That(buttons, Is.EqualTo(shown), $"reader {reader}, gender {gender}");
                offered += buttons.Count(b => b.Item2);
            }
        }

        Assert.That(offered, Is.Positive);
        Assert.That((await RowMessageAsync(Coordinator, "forms-not-filled", 98602))["canOpen"]!.GetValue<bool>(), Is.True, "a coordinator");
        Assert.That((await MessageAsync(Coordinator, "forms-not-filled", 98602, open: true))["number"]!.GetValue<string>(), Is.EqualTo(Number));
    }

    [Test]
    public async Task TC_REP_R28_02_no_report_answer_or_preview_holds_a_number()
    {
        var previews = 0;
        foreach (var key in Six)
        {
            var reply = await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/" + key);
            Assert.That(reply.Body, Does.Not.Contain(Digits).And.Not.Contain("token").IgnoreCase, key);
            foreach (var row in reply.Json!["rows"]!.AsArray())
            {
                Assert.That(row!["message"]!.AsObject().Select(p => p.Key), Is.EqualTo((string[])["canOpen", "openedBy", "openedAt"]), key);
                if (row["message"]!["canOpen"]!.GetValue<bool>())
                {
                    var shown = await MessageAsync(Super, key, row["id"]!.GetValue<int>(), open: false);
                    Assert.That(shown.ToJsonString(), Does.Not.Contain(Digits), key);
                    previews++;
                }
            }
        }

        Assert.That(previews, Is.GreaterThanOrEqualTo(Six.Length));
        var other = await ReportAsync(Super, "mcq-adherence");
        Assert.That(other["rows"]!.AsArray(), Is.Not.Empty.And.All.Matches<JsonNode>(r => !r!.AsObject().ContainsKey("message")));
    }

    // ---- TC-REP-R29: the record and the limit ----

    [Test]
    public async Task TC_REP_R29_01_an_opening_is_one_full_row_and_a_preview_none()
    {
        await MessageAsync(Super, "forms-not-filled", 98602, open: false);
        Assert.That(await RecordsAsync(), Is.Zero);

        var opened = await MessageAsync(Super, "forms-not-filled", 98602, open: true);

        Assert.That(opened.Select(p => p.Key), Is.EqualTo((string[])["text", "number"]));
        Assert.That(opened["number"]!.GetValue<string>(), Is.EqualTo(Number));
        var row = await TestDatabase.ScalarAsync<string>(
            "select string_agg(concat_ws(' ', user_id, teacher_token, class_id, report_key, created_at > now() - interval '5 minutes'), ';') from platform.report_messages", TestDatabase.OwnerConnection);
        Assert.That(row, Is.EqualTo($"{await UserIdAsync(Super)} {TeacherBa} 98602 forms-not-filled t"));
    }

    [Test]
    public async Task TC_REP_R29_02_the_61st_opening_of_an_hour_is_refused_also_when_five_are_sent_together()
    {
        var user = await UserIdAsync(Super);
        await TestDatabase.ExecuteAsync(
            $"insert into platform.report_messages (user_id, teacher_token, class_id, report_key) select {user}, {TeacherBa}, 98602, 'forms-not-filled' from generate_series(1, 59)");

        var replies = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendAsync(Super, "forms-not-filled", 98602, open: true)));

        Assert.That(replies.Count(r => r.Status == HttpStatusCode.OK), Is.EqualTo(1), string.Join('\n', replies.Select(r => r.Body)));
        Assert.That(replies.Count(r => r.Status == HttpStatusCode.TooManyRequests), Is.EqualTo(4));
        Assert.That(await RecordsAsync(), Is.EqualTo(60));
        await RefusedAsync(Super, "forms-not-filled", 98602, open: true, HttpStatusCode.TooManyRequests, TooMany);
        await MessageAsync(Super, "forms-not-filled", 98602, open: false);
        await MessageAsync(GentsAdmin, "forms-not-filled", 98602, open: true);

        await TestDatabase.ExecuteAsync("update platform.report_messages set created_at = created_at - interval '1 hour'");
        await MessageAsync(Super, "forms-not-filled", 98602, open: true);
    }

    [Test]
    public async Task TC_REP_R29_03_an_opening_that_cannot_be_recorded_gives_no_number_and_logs_none()
    {
        var before = logs.Lines.Count;
        await TestDatabase.ExecuteAsync("revoke insert on platform.report_messages from tsr_app");
        try
        {
            var reply = await SendAsync(Super, "forms-not-filled", 98602, open: true);

            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.InternalServerError), reply.Body);
            Assert.That(reply.Body, Does.Not.Contain(Digits));
            Assert.That(await RecordsAsync(), Is.Zero);
            var written = string.Join('\n', logs.Lines.Skip(before));
            Assert.That(written, Does.Not.Contain(Digits).And.Not.Contain("Salaamun").And.Not.Contain("Wk Teacher").And.Not.Contain(TeacherBa.ToString(CultureInfo.InvariantCulture)));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("grant insert on platform.report_messages to tsr_app");
        }
    }

    [Test]
    public async Task An_opening_about_an_account_that_was_deleted_meanwhile_is_409_without_a_number()
    {
        await TestDatabase.ExecuteAsync($"update identity.users set email = 'deleted-{TeacherBa}@deleted.invalid' where token = {TeacherBa}");

        await RefusedAsync(Super, "forms-not-filled", 98602, open: true, HttpStatusCode.Conflict, Gone);

        Assert.That(await RecordsAsync(), Is.Zero);
    }

    // ---- TC-REP-R30-01: opened by ----

    [Test]
    public async Task TC_REP_R30_01_the_row_says_who_opened_it_and_when_for_7_days_the_same_report_and_the_same_teacher()
    {
        var untouched = await RowMessageAsync(GentsAdmin, "forms-not-filled", 98602);
        Assert.That((untouched["canOpen"]!.GetValue<bool>(), untouched["openedBy"], untouched["openedAt"]), Is.EqualTo((true, (JsonNode?)null, (JsonNode?)null)));

        await MessageAsync(GentsAdmin, "forms-not-filled", 98602, open: true);
        await MessageAsync(Super, "forms-not-filled", 98602, open: true);

        var row = await RowMessageAsync(Coordinator, "forms-not-filled", 98602);
        Assert.That(row["openedBy"]!.GetValue<string>(), Is.EqualTo("Wk Super"), "the latest opening");
        Assert.That(row["openedAt"]!.GetValue<string>(), Does.Match(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$"));
        Assert.That((await RowMessageAsync(Super, "pending-work", 98602))["openedBy"], Is.Null, "another report");

        await TestDatabase.ExecuteAsync($"update classes.classes set teacher = {TeacherAlif} where id = 98602");
        Assert.That((await RowMessageAsync(Super, "forms-not-filled", 98602))["openedBy"], Is.Null, "another teacher");

        await TestDatabase.ExecuteAsync($"update classes.classes set teacher = {TeacherBa} where id = 98602");
        await TestDatabase.ExecuteAsync("update platform.report_messages set created_at = created_at - interval '8 days'");
        Assert.That((await RowMessageAsync(Super, "forms-not-filled", 98602))["openedBy"], Is.Null, "older than 7 days");
    }

    [Test]
    public async Task A_record_that_cannot_be_read_in_time_makes_the_report_say_so()
    {
        using var limited = Kit(clock, services => services.AddSingleton(ReportLimits.Default with { Time = TimeSpan.FromSeconds(3) }));
        await limited.SendAsync(Plain, HttpMethod.Get, "/saved-reports/forms-not-filled");
        await using var blocker = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await blocker.OpenAsync();
        await using var hold = new NpgsqlCommand("begin; lock table platform.report_messages in access exclusive mode", blocker);
        await hold.ExecuteNonQueryAsync();

        var reply = await limited.SendAsync(Super, HttpMethod.Get, "/saved-reports/forms-not-filled");

        Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.ServiceUnavailable, "The report could not be prepared in time. Please try again.")), reply.Body);
    }

    // ---- TC-REP-R47-01: account deletion ----

    [Test]
    public async Task TC_REP_R47_01_a_completed_deletion_removes_the_records_by_and_about_the_member_and_nothing_is_written_later()
    {
        await TestDeletionKit.ResetAsync();
        using var deletions = new TestDeletionKit(new FakeFirebase());
        await TestDeletionKit.AddAdminAsync();
        var target = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Target, TestDeletionKit.TargetMobile, []);
        var other = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Bystander, TestDeletionKit.BystanderMobile, []);
        await TestDatabase.ExecuteAsync(
            "insert into platform.report_messages (user_id, teacher_token, class_id, report_key) values "
            + $"({target}, {TestDeletionKit.Bystander}, 1, 'by'), ({other}, {TestDeletionKit.Target}, 2, 'about'), ({other}, {TestDeletionKit.Bystander}, 3, 'kept')");
        var requestId = await TestDeletionKit.AddRequestAsync(TestDeletionKit.Target);

        var reply = await deletions.CompleteAsync(TestDeletionKit.Admin, requestId);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(report_key, ',') from platform.report_messages", TestDatabase.OwnerConnection), Is.EqualTo("kept"));
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        var late = new[]
        {
            new ReportMessageOpened(target, TestDeletionKit.Bystander, 1, "forms-late"),
            new ReportMessageOpened(other, TestDeletionKit.Target, 1, "forms-late"),
        };
        foreach (var opening in late)
        {
            Assert.That(await ReportMessages.OpenAsync(source, opening, 60, CancellationToken.None), Is.EqualTo(ReportMessageResult.NotRecorded));
        }

        Assert.That(await RecordsAsync(), Is.EqualTo(1));
    }

    // The erasure holds the same locks until its transaction commits, so an opening that arrives meanwhile waits for it and then sees the account gone.
    [Test]
    public async Task TC_REP_R47_02_an_opening_that_runs_into_a_deletion_waits_for_it_and_writes_nothing()
    {
        var opener = await UserIdAsync(Super);
        var teacher = await UserIdAsync(TeacherBa);
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        Task<ReportMessageResult> opening;
        await using (var tx = await source.BeginAsync(CancellationToken.None))
        {
            await ReportMessages.EraseAsync(tx, [teacher], TeacherBa, CancellationToken.None);
            await tx.ExecuteAsync($"update identity.users set email = {"deleted-" + TeacherBa + "@deleted.invalid"} where token = {TeacherBa}", CancellationToken.None);

            opening = ReportMessages.OpenAsync(source, new ReportMessageOpened(opener, TeacherBa, 98602, "forms-not-filled"), 60, CancellationToken.None);
            for (var i = 0; i < 100 && await MembershipTestKit.CountAsync("pg_locks", "locktype = 'advisory' and not granted") == 0; i++)
            {
                await Task.Delay(20);
            }

            Assert.That(opening.IsCompleted, Is.False, "it waits for the teacher's lock");
            await tx.CommitAsync(CancellationToken.None);
        }

        Assert.That(await opening, Is.EqualTo(ReportMessageResult.NotRecorded));
        Assert.That(await RecordsAsync(), Is.Zero);
    }
}
