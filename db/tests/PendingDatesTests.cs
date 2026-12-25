using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The dates behind a pending class form count (issue 381, PCF-R1 to R7): the same dates on Home, the pending report, its download and the coordinator's reminder, and the days of the class list that have a record.
/// Every date is relative to today (UTC). <c>W1</c> and <c>W2</c> are the Mondays of the two full weeks before this one, so both always lie in the last 28 days.
/// </summary>
public sealed class PendingDatesTests
{
    private const int Admin = 905101;
    private const int Teacher = 905102;
    private const int Student = 905103;
    private const int Coordinator = 905104;
    private const int NoProfile = 905105;
    private const int ClassA = 9881;
    private const int ClassB = 9882;
    private const int ClassC = 9883;
    private const int ClassD = 9884;
    private const int Monday = 1;
    private const int Tuesday = 2;
    private const int Thursday = 4;
    private const int Sunday = 7;
    private const string NothingPending = "Nothing is pending for this teacher";

    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];

    private MembershipTestKit kit = null!;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static DateOnly ThisMonday => Today.AddDays(-(((int)Today.DayOfWeek + 6) % 7));

    private static DateOnly W1 => ThisMonday.AddDays(-14);

    private static DateOnly W2 => ThisMonday.AddDays(-7);

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.outbox, platform.outbound_messages, notifications.user_notifications, notifications.notifications, notifications.user_devices, "
            + "assessment.spot_quizzes, assessment.standard_mcqs, classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Pd Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Pd Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Pd Student", "1");
        await MembershipTestKit.AddMemberAsync(Coordinator, "Pd Coordinator", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing");
    }

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Sql(DateOnly? day) => day is null ? "null" : $"date '{Iso(day.Value)}'";

    private static async Task ClassAsync(int id, int[] days, DateOnly? started, int teacher = Teacher, DateOnly? shutdown = null, DateOnly? completed = null)
    {
        await TestDatabase.ExecuteAsync(
            "insert into classes.classes (id, code, language_id, link, name, class_level_id, started_on, shutdown_on, completed_on, teacher, gender, format, status, created_by) values "
            + $"({id}, 'PD-{id}', 1, 'pd{id}', 'Pd {id}', 3, {Sql(started)}, {Sql(shutdown)}, {Sql(completed)}, {teacher}, 1, 'Offline', 'A', {Admin})");
        foreach (var day in days)
        {
            await TestDatabase.ExecuteAsync($"insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) values ({id}, {day}, 18, 0, 'Asia/Kolkata', {Admin})");
        }
    }

    private static Task FileAsync(int classId, DateOnly on, bool held = true, string? reason = null, bool deleted = false) =>
        TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, non_conduction_reason, created_by, deleted_at) values "
            + $"({classId}, {Teacher}, {Sql(on)}, {(held ? 1 : 0)}, {MembershipTestKit.Quote(reason)}, {Admin}, {(deleted ? "now()" : "null")})");

    private async Task<JsonNode> OkAsync(int caller, HttpMethod method, string path, string? body = null)
    {
        var reply = await kit.SendAsync(caller, method, path, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), path + " " + reply.Body);
        return reply.Json!;
    }

    private static string Days(DateOnly from, DateOnly to) => $"fromDay={Iso(from)}&toDay={Iso(to)}";

    /// <summary>The pending dates per class of the report, as <c>class id</c> to its days.</summary>
    private async Task<Dictionary<int, string[]>> ReportAsync(string query = "")
    {
        var report = await OkAsync(Admin, HttpMethod.Get, "/reports/pending?" + query);
        return report["teachers"]!.AsArray().SelectMany(t => t!["classes"]!.AsArray()).ToDictionary(
            c => c!["classId"]!.GetValue<int>(),
            c => Strings(c!["dates"]!));
    }

    private async Task<Dictionary<int, string[]>> HomeAsync()
    {
        var home = await OkAsync(Teacher, HttpMethod.Get, "/me/pending-forms");
        return home["items"]!.AsArray().ToDictionary(c => c!["classId"]!.GetValue<int>(), c => Strings(c!["dates"]!));
    }

    private static string[] Strings(JsonNode list) => [.. list.AsArray().Select(d => d!.GetValue<string>())];

    private static string[] IsoAll(params DateOnly[] days) => [.. days.Select(Iso)];

    private static string Nudge(bool send = false, string extra = "") => $"{{\"teacher\":{Teacher}{extra}{(send ? ",\"send\":true" : string.Empty)}}}";

    private async Task<string> NudgeBodyAsync(string extra = "") =>
        (await OkAsync(Admin, HttpMethod.Post, "/reports/pending/nudge", Nudge(extra: extra)))["body"]!.GetValue<string>();

    // "d MMM", with the year when it is not the year of the period's last day.
    private static string Short(DateOnly day, DateOnly periodEnd) => day.ToString(day.Year == periodEnd.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);

    [Test]
    public async Task PCF_R1_R3_two_records_in_one_week_do_not_hide_the_next_weeks_date_on_the_report_the_reminder_or_Home()
    {
        await ClassAsync(ClassA, [Sunday], W1);
        await FileAsync(ClassA, W1.AddDays(2));
        await FileAsync(ClassA, W1.AddDays(6));
        var pending = W2.AddDays(6);

        var report = await OkAsync(Admin, HttpMethod.Get, "/reports/pending");
        Assert.That(report["teachers"]![0]!["notFilled"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(report["teachers"]![0]!["classes"]![0]!["notFilled"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That((await ReportAsync())[ClassA], Is.EqualTo(IsoAll(pending)));
        Assert.That((await HomeAsync())[ClassA], Is.EqualTo(IsoAll(pending)));
        Assert.That(
            (await OkAsync(Teacher, HttpMethod.Get, "/me/pending-forms"))["items"]![0]!["formsPending"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(await NudgeBodyAsync(), Does.Contain($"Pending C Form(s): 1\n{Short(pending, Today.AddDays(-1))}\n"));
    }

    [Test]
    public async Task PCF_R3_a_record_of_the_same_week_covers_a_date_only_when_it_says_held_or_why_not()
    {
        await ClassAsync(ClassA, [Tuesday], W1);
        await FileAsync(ClassA, W1.AddDays(3));
        await FileAsync(ClassA, W2.AddDays(3), held: false, reason: "Rain");
        await ClassAsync(ClassB, [Tuesday], W1);
        await FileAsync(ClassB, W1.AddDays(1), held: false);
        await FileAsync(ClassB, W2.AddDays(3), held: false);
        await ClassAsync(ClassC, [Tuesday, Thursday], W1);
        await FileAsync(ClassC, W1.AddDays(1));
        await FileAsync(ClassC, W2.AddDays(1));
        await ClassAsync(ClassD, [Tuesday], W2);
        await FileAsync(ClassD, W2.AddDays(1), deleted: true);

        var report = await ReportAsync(Days(W1, W2.AddDays(6)));

        Assert.That(report.Keys, Is.EquivalentTo(new[] { ClassB, ClassD }), "held elsewhere in the week, not held with a reason, or one held form of a class that meets twice: nothing pending");
        Assert.That(report[ClassB], Is.EqualTo(IsoAll(W2.AddDays(1))), "the record on the day itself covers it; another day's record with no reason does not");
        Assert.That(report[ClassD], Is.EqualTo(IsoAll(W2.AddDays(1))), "a deleted record covers nothing");
    }

    [Test]
    public async Task PCF_R3_a_record_of_the_windows_first_week_before_the_window_covers_a_date_inside_it()
    {
        await ClassAsync(ClassA, [Thursday], W1);
        var window = Days(W1.AddDays(2), W1.AddDays(6));
        Assert.That((await ReportAsync(window))[ClassA], Is.EqualTo(IsoAll(W1.AddDays(3))));

        await FileAsync(ClassA, W1.AddDays(1));

        Assert.That(await ReportAsync(window), Is.Empty, "the class moved to Thursday after meeting on Tuesday of that week");
    }

    [Test]
    public async Task PCF_R3_a_record_of_the_windows_last_week_after_the_window_covers_a_date_inside_it()
    {
        await ClassAsync(ClassA, [Tuesday], W1);
        await FileAsync(ClassA, W1.AddDays(4));

        Assert.That(await ReportAsync(Days(W1, W1.AddDays(2))), Is.Empty);
    }

    [Test]
    public async Task A_class_counts_from_its_first_day_to_its_last_one_date_a_day_and_only_with_a_member_as_teacher()
    {
        await ClassAsync(ClassA, [.. EveryDay, Monday, Tuesday, 3], W1.AddDays(2), shutdown: W1.AddDays(4));
        await ClassAsync(ClassB, EveryDay, W1.AddDays(5), completed: W1.AddDays(5));
        await ClassAsync(ClassC, EveryDay, W1, teacher: NoProfile);
        await ClassAsync(ClassD, EveryDay, started: null);
        await TestDatabase.ExecuteAsync($"update classes.classes set created_at = {Sql(Today.AddDays(-2))} + interval '12 hours' where id = {ClassD}");

        var report = await ReportAsync(Days(W1, Today));

        Assert.That(report.Keys, Is.EquivalentTo(new[] { ClassA, ClassB, ClassD }));
        Assert.That(report[ClassA], Is.EqualTo(IsoAll(W1.AddDays(2), W1.AddDays(3), W1.AddDays(4))), "from started_on to shutdown_on, two slots on one day are one date");
        Assert.That(report[ClassB], Is.EqualTo(IsoAll(W1.AddDays(5))), "completed_on is the last day");
        Assert.That(report[ClassD], Is.EqualTo(IsoAll(Today.AddDays(-2), Today.AddDays(-1))), "with no started_on the first day is the UTC creation day; today is never counted");
    }

    [Test]
    public async Task PCF_R4_a_form_filled_after_the_preview_stops_the_send_and_nothing_is_recorded()
    {
        await ClassAsync(ClassA, [Sunday], W2);
        await NudgeBodyAsync();
        await FileAsync(ClassA, W2.AddDays(6));

        var reply = await kit.SendAsync(Admin, HttpMethod.Post, "/reports/pending/nudge", Nudge(send: true));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo(NothingPending));
        Assert.That(await MembershipTestKit.CountAsync("notifications.notifications"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "event_type = 'classes.teacher_nudged'"), Is.Zero);
    }

    [Test]
    public async Task PCF_R6_with_no_days_chosen_Home_the_report_and_the_reminder_cover_the_28_days_to_yesterday()
    {
        await ClassAsync(ClassA, EveryDay, new DateOnly(2020, 1, 6));
        var dates = IsoAll([.. Enumerable.Range(1, 28).Reverse().Select(back => Today.AddDays(-back))]);

        var report = await OkAsync(Admin, HttpMethod.Get, "/reports/pending");

        Assert.That(report["periodFrom"]!.GetValue<string>(), Is.EqualTo(Iso(Today.AddDays(-28))));
        Assert.That(report["periodTo"]!.GetValue<string>(), Is.EqualTo(Iso(Today.AddDays(-1))));
        Assert.That(report["from"]!.GetValue<string>(), Is.EqualTo(Today.AddDays(-28).ToString("MM-yyyy", CultureInfo.InvariantCulture)));
        Assert.That(report["to"]!.GetValue<string>(), Is.EqualTo(Today.AddDays(-1).ToString("MM-yyyy", CultureInfo.InvariantCulture)));
        Assert.That((await ReportAsync())[ClassA], Is.EqualTo(dates));
        Assert.That((await HomeAsync())[ClassA], Is.EqualTo(dates));
        Assert.That(await NudgeBodyAsync(), Does.Contain("Pending C Form(s): 28\n" + Short(Today.AddDays(-28), Today.AddDays(-1)) + ", "));
    }

    [Test]
    public async Task PCF_R6_days_chosen_are_the_period_on_the_report_and_the_reminder_and_win_over_months()
    {
        await ClassAsync(ClassA, EveryDay, new DateOnly(2020, 1, 6));
        var days = IsoAll(W1, W1.AddDays(1));

        var report = await OkAsync(Admin, HttpMethod.Get, $"/reports/pending?{Days(W1, W1.AddDays(1))}&from=01-2020&to=01-2020");

        Assert.That((report["periodFrom"]!.GetValue<string>(), report["periodTo"]!.GetValue<string>()), Is.EqualTo((days[0], days[1])));
        Assert.That(report["from"]!.GetValue<string>(), Is.EqualTo(W1.ToString("MM-yyyy", CultureInfo.InvariantCulture)));
        Assert.That(report["to"]!.GetValue<string>(), Is.EqualTo(W1.AddDays(1).ToString("MM-yyyy", CultureInfo.InvariantCulture)));
        Assert.That(Strings(report["teachers"]![0]!["classes"]![0]!["dates"]!), Is.EqualTo(days));
        var body = await NudgeBodyAsync($",\"fromDay\":\"{days[0]}\",\"toDay\":\"{days[1]}\",\"from\":\"01-2020\"");
        Assert.That(body, Does.Contain($"Pending C Form(s): 2\n{Short(W1, W1.AddDays(1))}, {Short(W1.AddDays(1), W1.AddDays(1))}\n"));
    }

    [Test]
    public async Task PCF_R6_months_are_their_own_first_and_last_day_and_the_last_day_counted_is_never_after_yesterday()
    {
        await ClassAsync(ClassA, EveryDay, new DateOnly(2020, 1, 6));

        var past = await OkAsync(Admin, HttpMethod.Get, "/reports/pending?from=03-2025&to=03-2025");
        Assert.That((past["periodFrom"]!.GetValue<string>(), past["periodTo"]!.GetValue<string>()), Is.EqualTo(("2025-03-01", "2025-03-31")), "no longer widened to whole weeks");
        Assert.That(past["teachers"]![0]!["notFilled"]!.GetValue<int>(), Is.EqualTo(31));

        var open = await OkAsync(Admin, HttpMethod.Get, $"/reports/pending?{Days(Today.AddDays(-2), Today.AddDays(5))}");
        Assert.That(open["periodTo"]!.GetValue<string>(), Is.EqualTo(Iso(Today.AddDays(-1))));

        var future = await OkAsync(Admin, HttpMethod.Get, $"/reports/pending?{Days(Today, Today.AddDays(5))}");
        Assert.That(future["teachers"]!.AsArray(), Is.Empty);
        Assert.That(future["periodTo"]!.GetValue<string>(), Is.EqualTo(Iso(Today.AddDays(5))));
    }

    [TestCase("fromDay=2025-01-01", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("toDay=2025-01-01", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("fromDay=&toDay=2025-01-01", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("fromDay=2025-02-30&toDay=2025-03-05", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("fromDay=2025-03-05&toDay=2025-03-04", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("fromDay=2025-01-01&toDay=2026-01-03", "The range can cover at most a year")]
    public async Task PCF_R6_bad_days_are_422_on_the_report_the_download_and_the_reminder(string query, string detail)
    {
        var body = string.Join(string.Empty, query.Split('&').Select(pair => pair.Split('=')).Select(p => $",\"{p[0]}\":\"{p[1]}\""));
        var replies = new[]
        {
            await kit.SendAsync(Admin, HttpMethod.Get, "/reports/pending?" + query),
            await kit.SendAsync(Admin, HttpMethod.Get, "/reports/pending/download?format=xlsx&" + query),
            await kit.SendAsync(Admin, HttpMethod.Post, "/reports/pending/nudge", Nudge(extra: body)),
        };

        foreach (var reply in replies)
        {
            Assert.That((reply.Status, reply.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, detail)), reply.Body);
        }
    }

    [Test]
    public async Task The_download_takes_the_same_period_and_names_it_by_months_when_months_were_sent_else_by_days()
    {
        await ClassAsync(ClassA, EveryDay, new DateOnly(2020, 1, 6));

        var days = await kit.DownloadAsync(Admin, $"/reports/pending/download?format=xlsx&{Days(W1, W1.AddDays(1))}");
        var months = await kit.DownloadAsync(Admin, "/reports/pending/download?format=xlsx&from=03-2025&to=03-2025");
        var none = await kit.DownloadAsync(Admin, "/reports/pending/download?format=xlsx");

        Assert.That(days.Disposition, Does.Contain($"Pending-Gents-{Iso(W1)}-to-{Iso(W1.AddDays(1))}.xlsx"));
        Assert.That(days.Cells(), Does.Contain($"Pending work: Gents, {Iso(W1)} to {Iso(W1.AddDays(1))}").And.Contain("2"));
        Assert.That(months.Disposition, Does.Contain("Pending-Gents-03-2025-to-03-2025.xlsx"));
        Assert.That(months.Cells(), Does.Contain("Pending work: Gents, 03-2025").And.Contain("31"));
        Assert.That(none.Disposition, Does.Contain($"Pending-Gents-{Iso(Today.AddDays(-28))}-to-{Iso(Today.AddDays(-1))}.xlsx"));
    }

    [Test]
    public async Task PCF_R5_the_class_list_gives_a_teacher_the_days_from_yesterday_on_that_have_a_record()
    {
        await ClassAsync(ClassA, EveryDay, new DateOnly(2020, 1, 6));
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, joined_on, status) values ({ClassA}, {Student}, date '2020-02-01', 'A')");
        await FileAsync(ClassA, Today.AddDays(3));
        await FileAsync(ClassA, Today);
        await FileAsync(ClassA, Today, held: false);
        await FileAsync(ClassA, Today.AddDays(-5));
        await FileAsync(ClassA, Today.AddDays(-1), deleted: true);

        var taught = await OkAsync(Teacher, HttpMethod.Get, "/classes");
        var attended = await OkAsync(Student, HttpMethod.Get, "/classes");

        Assert.That(Strings(taught[0]!["formDates"]!), Is.EqualTo(IsoAll(Today, Today.AddDays(3))));
        Assert.That(Strings(attended[0]!["formDates"]!), Is.Empty);

        await FileAsync(ClassA, Today.AddDays(-1));
        Assert.That(Strings((await OkAsync(Teacher, HttpMethod.Get, "/classes"))[0]!["formDates"]!), Is.EqualTo(IsoAll(Today.AddDays(-1), Today, Today.AddDays(3))));
    }
}
