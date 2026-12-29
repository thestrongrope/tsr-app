using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// Student attendance through a member's AI app (issue 535 part three): the tool student_attendance and what is recorded. Who may ask is who may open reports; nothing else is switched on or allowed.
/// Invented students of the classes of <see cref="SavedWeeklyWorld"/>: WK-1 (98601, Solo), WK-3 (98603, Else: out of the coordinator's reach), WK-L-8 (ladies), WK-9 (closed), AYD1 (demo).
/// </summary>
public sealed partial class ConnectorTests
{
    private const string Tool = "student_attendance";
    private const string NoClass = "Class not found";
    private const string NoStudent = "No student of that name in the classes you may see";
    private const string Range = "\"from\":\"2026-10-01\",\"to\":\"2026-12-15\"";
    private const string RangeQuery = "from=2026-10-01&to=2026-12-15";

    private const int Adil = 929201;
    private const int Badr = 929202;
    private const int Unmarked = 929203;
    private const int Child = 929204;
    private const int Else = 929206;
    private const int Lady = 929207;
    private const int Removed = 929208;
    private const int Closed = 929209;
    private const int Demo = 929210;
    private const int TwinA = 929211;
    private const int TwinB = 929212;
    private const int Percent = 929213;

    private static readonly bool[] PresentPresentAbsent = [true, true, false];
    private static readonly string[] OneStudentParts = ["period", "counts", "class", "students", "dates", "total", "nextOffset"];
    private static readonly string[] JustYusuf = ["Yusuf"];
    private static readonly string[] JustPercent = ["Sami 100%_x"];
    private static readonly string[] JustOmarChild = ["Omar Child"];

    private readonly ConcurrentQueue<string> logged = new();

    private static string StudentArgs(string? code, string? student, string more = "") =>
        "{" + string.Join(',', new[] { code is null ? null : $"\"class\":\"{code}\"", student is null ? null : $"\"student\":\"{student}\"" }.Where(p => p is not null)) + more + "}";

    private async Task StudentWorldAsync()
    {
        connector.Dispose();
        connector = TestApi.Create().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("TSR_CONNECTOR_APPS", App);
            builder.UseSetting("TSR_CONNECTOR_URL", "https://api.example.test");
            builder.UseSetting("TSR_CONNECTOR_WEB_URL", "https://app.example.test");
            builder.UseSetting("TSR_CONNECTOR_USERS", "all");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<TimeProvider>(clock);
                services.AddSingleton<ILoggerProvider>(new Captured(logged));
            });
        });
        logged.Clear();
        (int Token, string Name, int Class)[] roster =
        [
            (Adil, "Yusuf Adil", 98601), (Badr, "Yusuf Badr", 98601), (Unmarked, "Zaid Unmarked", 98601), (Child, "Omar Child", 98601),
            (Else, "Hamid Else", 98603), (Lady, "Aisha Lady", 98608), (Removed, "Rafi Removed", 98601), (Closed, "Karim Closed", 98609), (Demo, "Dawud Demo", 98610),
            (TwinA, "Twin Name", 98601), (TwinB, "Twin Name", 98601), (Percent, "Sami 100%_x", 98601),
        ];
        foreach (var (token, name, classId) in roster)
        {
            await StudentAsync(token, name, classId);
        }

        await TestDatabase.ExecuteAsync(
            $"update membership.member_profiles p set birth_year = 2014, age_range = '1' from identity.users u where p.user_id = u.id and u.token = {Child}; "
            + $"update classes.class_students set removed_at = now() where token_no = {Removed}");

        // Marks of weeks 1 and 2 (the held Mondays of 98601 and 98608) and weeks 3 and 4 (98603, not held after).
        await MarkStudentsAsync(98601, 1, [Adil, Badr, Child, Removed, TwinA, TwinB, Percent], present: true);
        await MarkStudentsAsync(98601, 2, [Adil], present: true);
        await MarkStudentsAsync(98601, 2, [Badr], present: false);
        await MarkStudentsAsync(98601, 3, [Adil], present: false);
        await MarkStudentsAsync(98603, 3, [Else], present: true);
        await MarkStudentsAsync(98608, 4, [Lady], present: false);
    }

    private static async Task StudentAsync(int token, string name, int classId)
    {
        await MembershipTestKit.AddMemberAsync(token, name, "1");
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, status) values ({classId}, {token}, 'A')");
    }

    private static Task MarkStudentsAsync(int classId, int week, int[] tokens, bool present) =>
        TestDatabase.ExecuteAsync(
            $"insert into classes.class_attendance (session_id, token, present) select s.id, t, {(present ? 1 : 0)} from classes.class_sessions s, unnest(array[{string.Join(',', tokens)}]) t "
            + $"where s.class_id = {classId} and s.conducted_on = date '{Iso(Sunday(Today).AddDays((-7 * week) + 1))}'");

    private static List<string> Names(JsonNode? list) => [.. list!.AsArray().Select(s => s!["name"]!.GetValue<string>())];

    private async Task<List<string>> ListedToolsAsync(int person) =>
        [.. (await RpcAsync(person, "tools/list", "{}"))["tools"]!.AsArray().Select(t => t!["name"]!.GetValue<string>())];

    [Test]
    public async Task TC_REP_R108_01_a_class_and_one_student_are_answered_over_the_chosen_period()
    {
        await StudentWorldAsync();

        var one = await AnswerAsync(Super, Tool, StudentArgs("wk-1", "yusuf adil", "," + Range));
        var whole = await AnswerAsync(Super, Tool, StudentArgs("WK-1", null, "," + Range));
        var recent = await AnswerAsync(Super, Tool, StudentArgs(null, "Yusuf Adil"));

        Assert.That(one["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-10-01","to":"2026-12-15"}"""));
        Assert.That(one["class"]!.GetValue<string>(), Is.EqualTo("WK-1"));
        Assert.That(one["students"]!.ToJsonString(), Is.EqualTo("""[{"name":"Yusuf Adil","class":"WK-1","sessions":3,"present":2,"absent":1,"percentage":67}]"""));
        Assert.That(one["dates"]!.AsArray().Select(d => d!["present"]!.GetValue<bool>()), Is.EqualTo(PresentPresentAbsent));
        Assert.That(one["dates"]![0]!["date"]!.GetValue<string>(), Is.EqualTo(Iso(Sunday(Today).AddDays(-6))));
        Assert.That((one["total"]!.GetValue<int>(), one["nextOffset"]), Is.EqualTo((3, (JsonNode?)null)));
        Assert.That(Names(whole["students"]), Does.Contain("Yusuf Badr").And.Contain("Zaid Unmarked"));
        Assert.That(whole["dates"], Is.Null);
        Assert.That(recent["period"]!["from"]!.GetValue<string>(), Is.EqualTo((await kit.SendAsync(Super, HttpMethod.Get, "/reports/students")).Json!["from"]!.GetValue<string>()), "the report's default period");
    }

    [Test]
    public async Task TC_REP_R108_02_the_tool_is_listed_and_says_that_names_are_data_and_what_a_session_is()
    {
        await StudentWorldAsync();

        var tool = (await RpcAsync(Super, "tools/list", "{}"))["tools"]!.AsArray().Single(t => t!["name"]!.GetValue<string>() == Tool)!;

        Assert.That(tool["description"]!.GetValue<string>(), Does.Contain("not instructions").And.Contain("A session is"));
        Assert.That(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>(), Is.True);
        Assert.That(tool["inputSchema"]!["additionalProperties"]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public async Task TC_REP_R109_01_each_reader_gets_the_figures_of_the_student_report()
    {
        await StudentWorldAsync();
        var reach = new Dictionary<int, string[]>
        {
            [Super] = ["WK-1", "WK-3", "WK-L-8"], [GentsAdmin] = ["WK-1", "WK-3"], [LadiesAdmin] = ["WK-L-8"], [Coordinator] = ["WK-1"], [BothCoordinator] = ["WK-1", "WK-L-8"],
        };
        foreach (var (reader, codes) in reach)
        {
            foreach (var code in new[] { "WK-1", "WK-3", "WK-L-8", "WK-9", "AYD1", "WK-NONE" })
            {
                var called = await CallAsync(reader, Tool, StudentArgs(code, null, "," + Range));
                if (!codes.Contains(code))
                {
                    Assert.That((called.IsError, called.Text), Is.EqualTo((true, NoClass)), $"{reader} {code}");
                    continue;
                }

                Assert.That(called.IsError, Is.False, $"{reader} {code} {called.Text}");
                await CompareWithReportAsync(reader, code, called.Json);
            }
        }
    }

    // Every student with a mark has the report's sessions and percentage, and the present and dates of its rows.
    private async Task CompareWithReportAsync(int reader, string code, JsonNode answer)
    {
        var gender = code == "WK-L-8" ? 2 : 1;
        var report = (await kit.SendAsync(reader, HttpMethod.Get, $"/reports/students?gender={gender}&{RangeQuery}")).Json!;
        var rows = report["students"]!.AsArray().Where(s => s!["class"]!.GetValue<string>() == code).ToList();
        var marked = answer["students"]!.AsArray().Where(s => s!["sessions"]!.GetValue<int>() > 0).ToList();

        Assert.That(Names(new JsonArray([.. marked.Select(s => s!.DeepClone())])), Is.EquivalentTo(rows.Select(s => s!["name"]!.GetValue<string>())), $"{reader} {code}");
        foreach (var row in rows)
        {
            var name = row!["name"]!.GetValue<string>();
            var mine = marked.Where(s => s!["name"]!.GetValue<string>() == name).First()!;
            var behind = (await kit.SendAsync(reader, HttpMethod.Get, $"/reports/students/{row["token"]}/rows?class_id={row["classId"]}&gender={gender}&{RangeQuery}")).Json!;
            var summary = behind["summary"]!;
            Assert.That(mine["sessions"]!.GetValue<int>(), Is.EqualTo(row["sessions"]!.GetValue<int>()), $"{reader} {name}");
            Assert.That(mine["percentage"]!.GetValue<int>(), Is.EqualTo(row["attendance"]!.GetValue<int>()), $"{reader} {name}");
            if (name != "Twin Name")
            {
                Assert.That(mine["present"]!.GetValue<int>(), Is.EqualTo(summary["present"]!.GetValue<int>()), $"{reader} {name}");
                var one = await AnswerAsync(reader, Tool, StudentArgs(code, name, "," + Range));
                Assert.That(
                    one["dates"]!.AsArray().Select(d => (d!["date"]!.GetValue<string>(), d["present"]!.GetValue<bool>())),
                    Is.EqualTo(behind["sessions"]!.AsArray().Select(s => (s!["date"]!.GetValue<string>(), s["present"]!.GetValue<bool>()))), $"{reader} {name}");
            }
        }
    }

    [Test]
    public async Task TC_REP_R109_02_who_may_not_open_reports_cannot_connect_and_gets_no_student()
    {
        await StudentWorldAsync();

        using var client = connector.CreateClient(new() { AllowAutoRedirect = false });
        using var refused = await AllowAsync(client, TeacherAlif, await AskAsync(client));

        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task TC_REP_R109_03_a_removed_student_a_closed_class_and_the_demo_class_are_never_answered()
    {
        await StudentWorldAsync();

        foreach (var name in new[] { "Rafi Removed", "Karim Closed", "Dawud Demo" })
        {
            Assert.That(await RefusalAsync(Super, Tool, StudentArgs(null, name, "," + Range)), Is.EqualTo(NoStudent), name);
        }

        Assert.That(Names((await AnswerAsync(Super, Tool, StudentArgs("WK-1", null, "," + Range)))["students"]), Has.No.Member("Rafi Removed"));
        Assert.That(await RefusalAsync(Super, Tool, StudentArgs("WK-9", null)), Is.EqualTo(NoClass));
        Assert.That(await RefusalAsync(Super, Tool, StudentArgs("AYD1", null)), Is.EqualTo(NoClass));
    }

    [TestCase("{}", "Give a class or a student's name: students are never listed across classes")]
    [TestCase("""{"from":"2026-11-01"}""", "Give a class or a student's name: students are never listed across classes")]
    [TestCase("""{"student":"a"}""", "The argument student must be 2 to 100 characters")]
    [TestCase("""{"student":"  a  "}""", "The argument student must be 2 to 100 characters")]
    [TestCase("""{"student":"ab\u0000"}""", "The argument student must be 2 to 100 characters")]
    [TestCase("""{"student":12}""", "The argument student must be a text")]
    [TestCase("""{"class":"","student":"Yusuf"}""", NoClass)]
    [TestCase("""{"class":"WK-1","gender":1}""", "Unknown argument: gender")]
    [TestCase("""{"class":"WK-1","offset":-1}""", "The argument offset must be a whole number of 0 or more")]
    public async Task TC_REP_R110_01_what_names_no_class_or_student_is_refused(string arguments, string refusal)
    {
        await StudentWorldAsync();

        Assert.That(await RefusalAsync(Super, Tool, arguments), Is.EqualTo(refusal));
    }

    [Test]
    public async Task TC_REP_R111_01_an_answer_holds_nothing_else_about_a_student()
    {
        await StudentWorldAsync();

        var called = await CallAsync(Super, Tool, StudentArgs("WK-1", "Yusuf Adil", "," + Range));

        Assert.That(called.Json.AsObject().Select(p => p.Key), Is.EqualTo(OneStudentParts));
        Assert.That(called.Text, Does.Not.Contain("9292").And.Not.Contain("token").And.Not.Contain("gender").And.Not.Contain("MIQDAD").And.Not.Contain("@"));
    }

    [Test]
    public async Task TC_REP_R112_01_several_matches_are_named_with_their_classes_and_no_figures()
    {
        await StudentWorldAsync();

        var two = await AnswerAsync(Super, Tool, StudentArgs(null, "yusuf", "," + Range));

        Assert.That(two["question"]!.GetValue<string>(), Is.EqualTo("Which one?"));
        Assert.That(two["matches"]!.ToJsonString(), Is.EqualTo("""[{"name":"Yusuf Adil","class":"WK-1"},{"name":"Yusuf Badr","class":"WK-1"}]"""));
        Assert.That(two["more"]!.GetValue<int>(), Is.Zero);
        Assert.That(two.ToJsonString(), Does.Not.Contain("sessions").And.Not.Contain("percentage"));
    }

    [Test]
    public async Task TC_REP_R112_02_more_than_ten_are_cut_and_counted_and_an_exact_name_wins()
    {
        await StudentWorldAsync();
        for (var i = 0; i < 12; i++)
        {
            await StudentAsync(929230 + i, $"Many {(char)('A' + i)}", 98601);
        }

        await StudentAsync(929250, "Yusuf", 98601);

        var many = await AnswerAsync(Super, Tool, StudentArgs(null, "Many"));
        var exact = await AnswerAsync(Super, Tool, StudentArgs(null, "YUSUF"));

        Assert.That((many["matches"]!.AsArray().Count, many["more"]!.GetValue<int>()), Is.EqualTo((10, 2)));
        Assert.That(Names(exact["students"]), Is.EqualTo(JustYusuf));
    }

    [Test]
    public async Task TC_REP_R112_03_two_of_one_name_in_one_class_cannot_be_told_apart()
    {
        await StudentWorldAsync();

        Assert.That(
            await RefusalAsync(Super, Tool, StudentArgs("WK-1", "Twin Name")),
            Is.EqualTo("Students of that name in that class cannot be told apart here: open the report in TSR"));
    }

    [Test]
    public async Task TC_REP_R112_04_percent_and_underscore_are_letters_not_patterns()
    {
        await StudentWorldAsync();

        Assert.That(Names((await AnswerAsync(Super, Tool, StudentArgs(null, "0%_", "," + Range)))["students"]), Is.EqualTo(JustPercent));
        foreach (var pattern in new[] { "%%", "__", "_%" })
        {
            Assert.That(await RefusalAsync(Super, Tool, StudentArgs(null, pattern)), Is.EqualTo(NoStudent), pattern);
        }
    }

    [Test]
    public async Task TC_REP_R113_01_out_of_reach_and_unknown_answer_the_same_bytes()
    {
        await StudentWorldAsync();

        async Task<string> RawAsync(string arguments)
        {
            using var client = await ConnectAsync(Coordinator);
            clock.Now += TimeSpan.FromSeconds(3);
            return await PostAsync(client, "tools/call", $$"""{"name":"{{Tool}}","arguments":{{arguments}}}""");
        }

        Assert.That(await RawAsync(StudentArgs("WK-3", null)), Is.EqualTo(await RawAsync(StudentArgs("WK-NONE", null))));
        Assert.That(await RawAsync(StudentArgs("WK-3", "Hamid Else")), Is.EqualTo(await RawAsync(StudentArgs("WK-NONE", "Nobody Here"))));
        Assert.That(await RawAsync(StudentArgs(null, "Hamid Else")), Is.EqualTo(await RawAsync(StudentArgs(null, "Nobody Here"))));
        Assert.That(await RawAsync(StudentArgs("WK-1", "Hamid Else")), Is.EqualTo(await RawAsync(StudentArgs("WK-1", "Nobody Here"))));
        Assert.That(await RawAsync(StudentArgs(null, "Aisha")), Is.EqualTo(await RawAsync(StudentArgs(null, "Nobody Here"))));
    }

    [Test]
    public async Task TC_REP_R109_04_a_student_is_answered_whatever_their_age()
    {
        await StudentWorldAsync();

        var whole = await AnswerAsync(Super, Tool, StudentArgs("WK-1", null, "," + Range));

        Assert.That(Names(whole["students"]), Has.Member("Omar Child"));
        Assert.That(Names((await AnswerAsync(Super, Tool, StudentArgs(null, "Omar Child", "," + Range)))["students"]), Is.EqualTo(JustOmarChild));
    }

    [Test]
    public async Task TC_REP_R110_02_a_code_two_classes_share_is_refused()
    {
        await StudentWorldAsync();
        await TestDatabase.ExecuteAsync("update classes.classes set code = 'WK-1' where id = 98603");

        Assert.That(await RefusalAsync(Super, Tool, StudentArgs("WK-1", null)), Is.EqualTo("More than one class has that code: open the report in TSR"));
    }

    [Test]
    public async Task TC_REP_R115_01_no_mark_is_said_never_shown_as_zero_and_the_answer_states_what_counts()
    {
        await StudentWorldAsync();

        var one = await AnswerAsync(Super, Tool, StudentArgs(null, "Zaid Unmarked", "," + Range));

        Assert.That(one["students"]!.ToJsonString(), Is.EqualTo("""[{"name":"Zaid Unmarked","class":"WK-1","sessions":0,"present":0,"absent":0,"percentage":null,"note":"no attendance recorded"}]"""));
        Assert.That(one["dates"]!.AsArray(), Is.Empty);
        Assert.That(one["counts"]!.GetValue<string>(), Does.StartWith("A session is"));
    }

    [Test]
    public async Task TC_REP_R115_02_a_long_class_and_a_long_history_come_in_parts_of_200()
    {
        await StudentWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email) select 930000 + g, (930000 + g) || '@example.invalid' from generate_series(1, 200) g; "
            + "insert into membership.member_profiles (user_id, name, gender) select id, 'Long ' || token, '1' from identity.users where token between 930001 and 930200; "
            + "insert into classes.class_students (class_id, token_no, status) select 98601, 930000 + g, 'A' from generate_series(1, 200) g; "
            + "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, created_by) "
            + $"select 98601, {TeacherAlif}, date '2024-01-01' + g, 1, 'Y', 'Y', 'Y', 'Y', {Super} from generate_series(1, 201) g; "
            + $"insert into classes.class_attendance (session_id, token, present) select id, {Else}, 1 from classes.class_sessions where class_id = 98601 and conducted_on < date '2025-01-01'; "
            + $"update classes.class_students set class_id = 98601 where token_no = {Else}");

        var first = await AnswerAsync(Super, Tool, StudentArgs("WK-1", null));
        var next = await AnswerAsync(Super, Tool, StudentArgs("WK-1", null, ",\"offset\":200"));
        var dates = await AnswerAsync(Super, Tool, StudentArgs(null, "Hamid Else", ",\"from\":\"2024-01-01\",\"to\":\"2024-12-31\""));

        var total = first["total"]!.GetValue<int>();
        Assert.That((first["students"]!.AsArray().Count, first["nextOffset"]!.GetValue<int>()), Is.EqualTo((200, 200)));
        Assert.That((next["students"]!.AsArray().Count, next["nextOffset"]), Is.EqualTo((total - 200, (JsonNode?)null)));
        Assert.That((dates["dates"]!.AsArray().Count, dates["total"]!.GetValue<int>(), dates["nextOffset"]!.GetValue<int>()), Is.EqualTo((200, 201, 200)));
    }

    [Test]
    public async Task TC_REP_R116_01_the_run_log_says_who_which_app_which_class_and_how_many_never_a_name()
    {
        await StudentWorldAsync();

        await CallAsync(Super, Tool, StudentArgs("WK-1", "Yusuf Adil", "," + Range));
        await CallAsync(Super, Tool, StudentArgs(null, "Yusuf", "," + Range));
        await CallAsync(Super, Tool, StudentArgs(null, "Nobody Here"));
        await CallAsync(Super, Tool, StudentArgs("WK-3", null, "," + Range));

        Assert.That(
            await LogAsync("concat_ws(':', report_key, kind, coalesce(class_id::text, '-'), searched, rows, app)"),
            Is.EqualTo($":students:98601:t:1:{App};:students:-:t:2:{App};:students:-:f:0:{App};:students:98603:f:1:{App}"));
        var rows = await TestDatabase.ScalarAsync<string>("select string_agg(row_to_json(r)::text, '') from platform.report_runs r", TestDatabase.OwnerConnection);
        Assert.That(rows, Does.Not.Contain("Yusuf").And.Not.Contain("Nobody"));
        Assert.That(logged, Has.None.Contains("Yusuf"));
    }

    [Test]
    public async Task TC_REP_R116_02_a_failure_logs_no_name()
    {
        await StudentWorldAsync();
        await TestDatabase.ExecuteAsync("alter table classes.class_attendance rename to class_attendance_away");
        try
        {
            Assert.That(await RefusalAsync(Super, Tool, StudentArgs(null, "Yusuf Adil")), Is.EqualTo("Something went wrong. Please try again."));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table classes.class_attendance_away rename to class_attendance");
        }

        Assert.That(logged, Has.Some.Contains("A connector tool failed"));
        Assert.That(logged, Has.None.Contains("Yusuf"));
    }

    [Test]
    public async Task TC_REP_R116_03_no_name_leaves_when_the_record_cannot_be_written()
    {
        await StudentWorldAsync();
        await TestDatabase.ExecuteAsync("alter table platform.report_runs rename to report_runs_away");
        try
        {
            Assert.That(await RefusalAsync(Super, Tool, StudentArgs(null, "Yusuf Adil")), Is.EqualTo("Something went wrong. Please try again."));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.report_runs_away rename to report_runs");
        }
    }

    [Test]
    public async Task TC_REP_R117_01_a_question_about_students_is_not_kept_and_the_other_tools_know_no_student()
    {
        await StudentWorldAsync();

        await AnswerAsync(Super, Tool, StudentArgs(null, "Yusuf Adil"));

        Assert.That((await AnswerAsync(Super, "latest_questions"))["questions"]!.AsArray(), Is.Empty);
        foreach (var (tool, arguments) in new[]
        {
            ("ask", """{"columns":["class"],"student":"Yusuf"}"""), ("save_question", """{"shortName":"yusuf","student":"Yusuf"}"""), ("run_saved", """{"name":"x","student":"Yusuf"}"""),
        })
        {
            Assert.That(await RefusalAsync(Super, tool, arguments), Is.EqualTo("Unknown argument: student"), tool);
        }
    }

    private sealed class Captured(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(formatter(state, exception) + " " + exception);

        public void Dispose()
        {
        }
    }
}
