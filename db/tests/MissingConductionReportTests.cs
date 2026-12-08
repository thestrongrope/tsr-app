using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// GET /reports/missing-conduction (PHP web/api_conduction_report.php): the notifier's weekly reminder source. The key only: no setting 500, no or a wrong header 401, both before the database is touched.
/// Window 2025-12-01 (Monday) to 2025-12-14 (Sunday); every class meets on Mondays, so 1 and 8 December are expected. A date is covered by a record on it, else by a conducted record or
/// a not-conducted record with a reason in the same ISO week.
/// </summary>
public sealed class MissingConductionReportTests
{
    private const string Key = "synthetic-test-report-key-not-a-secret-0001";
    private const string Window = "from_date=2025-12-01&to_date=2025-12-14";
    private const string Path = "/reports/missing-conduction?" + Window;
    private const int Admin = 903401;
    private const int T1 = 903411;
    private const int T2 = 903412;
    private const int T3 = 903413;
    private const int T4 = 903414;
    private const int T5 = 903415;
    private const int C1 = 9961;
    private const int C2 = 9962;
    private const int C3 = 9963;
    private const int C4 = 9964;
    private const int C5 = 9965;
    private const int C6 = 9966;
    private const int C7 = 9967;
    private const int C8 = 9968;
    private const int C9 = 9969;

    private static readonly string[] ByMissing = ["Mc Teacher One", "Mc Teacher Four", "Mc Teacher Three", "Mc Teacher Two"];
    private static readonly string[] TeacherThree = ["Mc Teacher Three"];
    private static readonly string[] AnswerKeys = ["date_range", "filters", "messages", "summary"];
    private static readonly string[] ReminderKeys = ["teacher_name", "teacher_mobile", "total_classes", "total_missing", "message"];

    private MembershipTestKit open = null!;
    private MembershipTestKit keyed = null!;

    [OneTimeSetUp]
    public void Start()
    {
        open = new MembershipTestKit();
        keyed = new MembershipTestKit("TSR_REPORT_API_KEY", Key);
    }

    [OneTimeTearDown]
    public void Stop()
    {
        open.Dispose();
        keyed.Dispose();
    }

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade");
        await MembershipTestKit.AddMemberAsync(Admin, "Mc Admin", "1");
        foreach (var (token, name, mobile, country) in new[]
        {
            (T1, "Mc Teacher One", "9000000001", "India"),
            (T2, "Mc Teacher Two", "12345", "India"),
            (T3, "Mc Teacher Three", "+255700000003", ""),
            (T4, "Mc Teacher Four", "00 44 7700 900004", "Kenya"),
            (T5, "Mc Teacher Five", "9000000005", "India"),
        })
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
            await TestDatabase.ExecuteAsync($"update membership.member_profiles set mobile = {MembershipTestKit.Quote(mobile)}, country = {MembershipTestKit.Quote(country)} where user_id = (select id from identity.users where token = {token})");
        }

        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (2, 'AZ', 'ABUZAR', 2), (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, started_on, teacher, gender, format, city, status, created_by) values "
            + Row(C1, "MC-1", 3, "2025-01-06", T1, 1, "Rmcity", "A") + ", "
            + Row(C2, "MC-2", 3, "2025-01-06", T1, 1, "Rmcity", "A") + ", "
            + Row(C3, "MC-3", 3, "2025-01-06", T2, 1, "Rmcity", "A") + ", "
            + Row(C4, "MC-4", 3, "2025-01-06", T2, 1, "Rmcity", "A") + ", "
            + Row(C5, "MC-5", 3, "2025-01-06", T3, 2, "Rmcity", "A") + ", "
            + Row(C6, "MC-6", 2, "2025-01-06", T3, 1, "Othercity", "A") + ", "
            + Row(C7, "MC-7", 3, "2025-01-06", T5, 1, "Rmcity", "I") + ", "
            + Row(C8, "MC-8", 3, "2025-01-06", T4, 1, "Rmcity", "A") + ", "
            + Row(C9, "MC-9", 3, "2025-12-05", T4, 1, "Rmcity", "A") + "; "
            + "insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by) "
            + "select id, 1, 18, 0, 'Asia/Kolkata', 1 from classes.classes; "
            + "insert into classes.class_schedules (class_id, day, hour, minute, timezone, created_by, deleted_at) select id, 3, 18, 0, 'Asia/Kolkata', 1, now() from classes.classes; "
            + "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, non_conduction_reason, created_by) values "
            + $"({C2}, {T1}, '2025-12-01', 0, null, {T1}), "
            + $"({C3}, {T2}, '2025-12-03', 1, null, {T2}), ({C3}, {T2}, '2025-12-11', 0, 'Eid', {T2}), "
            + $"({C4}, {T2}, '2025-12-03', 0, null, {T2}), ({C4}, {T2}, '2025-12-04', 0, '', {T2}), ({C4}, {T2}, '2025-12-05', 0, '0', {T2}), "
            + $"({C4}, {T2}, '2025-11-24', 1, null, {T2}), ({C4}, {T2}, '2025-12-15', 1, null, {T2})");
        await TestDatabase.ExecuteAsync($"insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by, deleted_at) values ({C8}, {T4}, '2025-12-01', 1, {T4}, now())");
    }

    private static string Row(int id, string code, int level, string started, int teacher, int gender, string city, string status) =>
        $"({id}, '{code}', 1, 'mclnk{id}', 'Mc {code}', {level}, '{started}', {teacher}, {gender}, 'Offline', '{city}', '{status}', {Admin})";

    private async Task<JsonNode> GetAsync(string path)
    {
        var reply = await keyed.SendWithKeyAsync(path, Key);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private static string[] Names(JsonNode answer) => [.. answer["messages"]!.AsArray().Select(m => m!["teacher_name"]!.GetValue<string>())];

    [Test]
    public async Task Without_the_setting_the_report_is_a_500_whatever_the_header_says()
    {
        var withKey = await open.SendWithKeyAsync(Path, Key);
        var without = await open.SendWithKeyAsync(Path, null);

        Assert.That(withKey.Status, Is.EqualTo(HttpStatusCode.InternalServerError), withKey.Body);
        Assert.That(withKey.Detail, Is.EqualTo("API key authentication is not configured."));
        Assert.That(without.Status, Is.EqualTo(HttpStatusCode.InternalServerError));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("synthetic-test-report-key-not-a-secret-0002")]
    [TestCase("synthetic-test-report-key-not-a-secret-0001 ")]
    public async Task A_missing_or_wrong_key_is_a_401_and_leaks_nothing(string? sent)
    {
        var reply = await keyed.SendWithKeyAsync(Path, sent);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized), reply.Body);
        Assert.That(reply.Detail, Is.EqualTo("Invalid API key."));
        Assert.That(reply.Body, Does.Not.Contain("teacher").And.Not.Contain(Key));
    }

    [Test]
    public async Task A_member_s_sign_in_is_not_a_way_in()
    {
        var reply = await keyed.SendAsync(Admin, HttpMethod.Get, Path);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Unauthorized), reply.Body);
    }

    [Test]
    public async Task The_key_is_checked_before_the_database_is_touched()
    {
        using var unreachable = new MembershipTestKit(builder =>
        {
            builder.UseSetting("TSR_DB", "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=1;Command Timeout=1");
            builder.UseSetting("TSR_REPORT_API_KEY", Key);
        });

        var refused = await unreachable.SendWithKeyAsync(Path, "wrong");

        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Unauthorized), refused.Body);
    }

    [Test]
    public async Task A_key_shorter_than_32_characters_stops_the_API_from_starting()
    {
        using var weak = new MembershipTestKit("TSR_REPORT_API_KEY", "too-short");

        var failure = await Assert.CatchAsync(async () => await weak.SendWithKeyAsync(Path, "too-short"));

        Assert.That(failure!.ToString(), Does.Contain("TSR_REPORT_API_KEY is shorter than 32").And.Not.Contain("too-short"));
    }

    [Test]
    public async Task A_teacher_with_dates_to_record_gets_one_message_with_the_classes_the_count_and_the_text()
    {
        var answer = await GetAsync(Path + "&city=Rmcity");

        var one = answer["messages"]!.AsArray().Single(m => m!["teacher_name"]!.GetValue<string>() == "Mc Teacher One")!;
        Assert.That(one["teacher_mobile"]!.GetValue<string>(), Is.EqualTo("+919000000001"));
        Assert.That(one["total_classes"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(one["total_missing"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(one["message"]!.GetValue<string>(), Is.EqualTo(
            "Salaamun Alaikum\n\nPending C Form Reminder\n\n"
            + "Class Number: MC-1\nPending C Form(s): 2\nDate(s):\n1. 01-Dec-2025\n2. 08-Dec-2025\n\n"
            + "Class Number: MC-2\nPending C Form(s): 1\nDate(s):\n1. 08-Dec-2025\n\n"
            + "Link: https://account.thestrongrope.com\n\nTSR CC Team"));
    }

    [Test]
    public async Task A_record_on_the_date_a_conducted_record_in_the_week_and_a_reason_in_the_week_each_cover_a_date()
    {
        var answer = await GetAsync(Path + "&city=Rmcity");

        var codes = answer["messages"]!.AsArray().SelectMany(m => m!["message"]!.GetValue<string>().Split('\n').Where(l => l.StartsWith("Class Number: ", StringComparison.Ordinal))).ToList();
        Assert.That(codes, Does.Not.Contain("Class Number: MC-3"), "a conducted record and a reason cover both Mondays");
        Assert.That(codes, Does.Contain("Class Number: MC-1").And.Contain("Class Number: MC-2"));
        var two = answer["messages"]!.AsArray().Single(m => m!["teacher_name"]!.GetValue<string>() == "Mc Teacher Two")!;
        Assert.That(two["message"]!.GetValue<string>(), Does.Contain("MC-4\nPending C Form(s): 2\nDate(s):\n1. 01-Dec-2025\n2. 08-Dec-2025"), "no reason, an empty or 0 reason, and records outside the window cover nothing");
    }

    [Test]
    public async Task A_number_that_cannot_be_completed_is_empty_and_a_trunk_prefix_takes_the_country_s_code()
    {
        var answer = await GetAsync(Path);

        var mobiles = answer["messages"]!.AsArray().ToDictionary(m => m!["teacher_name"]!.GetValue<string>(), m => m!["teacher_mobile"]!.GetValue<string>());
        Assert.That(mobiles["Mc Teacher Two"], Is.EqualTo(string.Empty));
        Assert.That(mobiles["Mc Teacher Four"], Is.EqualTo("+447700900004"));
    }

    [Test]
    public async Task Deleted_sessions_and_deleted_schedule_days_do_not_count_and_a_late_start_trims_the_dates()
    {
        var answer = await GetAsync(Path);

        var four = answer["messages"]!.AsArray().Single(m => m!["teacher_name"]!.GetValue<string>() == "Mc Teacher Four")!;
        Assert.That(four["total_classes"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(four["total_missing"]!.GetValue<int>(), Is.EqualTo(3), "MC-8: both Mondays (its one record is deleted); MC-9 started 5 December: only 8 December");
        Assert.That(four["message"]!.GetValue<string>(), Does.Contain("MC-9\nPending C Form(s): 1\nDate(s):\n1. 08-Dec-2025"));
    }

    [Test]
    public async Task Messages_are_sorted_by_the_dates_missing_and_the_summary_counts_classes_and_teachers()
    {
        var answer = await GetAsync(Path);

        Assert.That(Names(answer), Is.EqualTo(ByMissing));
        Assert.That(answer["summary"]!.ToJsonString(), Is.EqualTo("""{"total_classes":7,"classes_with_missing_data":6,"classes_up_to_date":1,"teachers_to_contact":4}"""));
        Assert.That(answer["date_range"]!.ToJsonString(), Is.EqualTo("""{"start":"2025-12-01","end":"2025-12-14"}"""));
        Assert.That(answer["filters"]!.ToJsonString(), Is.EqualTo("""{"gender":"gents","lang":"hinglish","city":null,"country":null,"levels":null}"""));
    }

    [Test]
    public async Task The_answer_holds_no_member_data_beyond_the_reminders()
    {
        var answer = await GetAsync(Path);

        Assert.That(((JsonObject)answer).Select(p => p.Key), Is.EquivalentTo(AnswerKeys));
        Assert.That(((JsonObject)answer["messages"]![0]!).Select(p => p.Key), Is.EquivalentTo(ReminderKeys));
        Assert.That(answer.ToJsonString(), Does.Not.Contain("invalid"), "no email address");
    }

    [Test]
    public async Task The_gender_levels_and_city_filters_narrow_the_classes()
    {
        var ladies = await GetAsync(Path + "&gender=ladies");
        var abuzar = await GetAsync(Path + "&levels=abuzar,nobody");
        var nobody = await GetAsync(Path + "&levels=nobody");
        var city = await GetAsync(Path + "&city=Othercity&lang=english");
        var none = await GetAsync(Path + "&city=Nowhere");

        Assert.That(Names(ladies), Is.EqualTo(TeacherThree));
        Assert.That(ladies["summary"]!["total_classes"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(Names(abuzar), Is.EqualTo(TeacherThree));
        Assert.That(abuzar["filters"]!["levels"]!.GetValue<string>(), Is.EqualTo("abuzar,nobody"));
        Assert.That(nobody["summary"]!["total_classes"]!.GetValue<int>(), Is.EqualTo(7), "an unknown level means every level");
        Assert.That(city["summary"]!["total_classes"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(city["filters"]!["lang"]!.GetValue<string>(), Is.EqualTo("english"));
        Assert.That(none["summary"]!.ToJsonString(), Is.EqualTo("""{"total_classes":0,"classes_with_missing_data":0,"classes_up_to_date":0,"teachers_to_contact":0}"""));
        Assert.That(none["messages"]!.AsArray(), Is.Empty);
    }

    [TestCase("from_date=2025-13-45&to_date=2025-12-14")]
    [TestCase("from_date=2025-12-01&to_date=2026-12-14")]
    [TestCase("leeway=-1")]
    [TestCase("leeway=99999")]
    public async Task A_date_that_is_not_a_day_a_window_over_a_year_or_a_wild_leeway_is_a_422_with_a_detail(string query)
    {
        var reply = await keyed.SendWithKeyAsync("/reports/missing-conduction?" + query, Key);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(reply.Detail, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public async Task Without_dates_the_window_is_three_weeks_ending_leeway_days_before_today()
    {
        var answer = await GetAsync("/reports/missing-conduction?leeway=5");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.That(answer["date_range"]!["end"]!.GetValue<string>(), Is.EqualTo(today.AddDays(-5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
        Assert.That(answer["date_range"]!["start"]!.GetValue<string>(), Is.EqualTo(today.AddDays(-21).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
    }
}
