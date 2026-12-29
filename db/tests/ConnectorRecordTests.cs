using System.Net;
using System.Text.Json.Nodes;
using Npgsql;
using NUnit.Framework;
using Tsr.Platform.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// A student's record through a member's AI app (issue 535 section 16, REP-R132 to R144): attendance, MCQs and recitation of one student, as the student performance report's page shows them, and the kept questions.
/// Invented students, MCQs and marks on <see cref="ConnectorTests.StudentWorldAsync"/>.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string Record = "student_record";
    private const string NoNumber = "No student of that number in the classes you may see";
    private const string AskAgain = "Ask this again in your AI app";
    private const string NoMarks = "MCQs and recitation are shown only for a period in which attendance was recorded";
    private const string LeftOut = "The recitation dates are left out: some of it was given in a class you may not open";

    private static readonly string[] RecordParts = ["attendance", "mcqs", "recitation"];
    private static readonly string[] RecordKeys = ["period", "counts", "student", "attendance", "mcqs", "recitation", "question"];
    private static readonly string[] StudentKeys = ["name", "number", "class", "level"];
    private static readonly string[] AttendanceKeys = ["sessions", "present", "percentage", "dates"];
    private static readonly string[] McqKeys = ["published", "answered", "answeredPercentage", "correct", "questions", "score", "rows"];
    private static readonly string[] McqRowKeys = ["name", "topic", "publishedOn", "answered", "correct", "questions"];
    private static readonly string[] RecitationKeys = ["total", "dates"];

    // Adil: present twice of three, one of two MCQs answered with 2 of 3 right, recitation 10 in WK-1 and 7 in WK-3 (out of the coordinator's reach). Badr answered nothing. Zaid has no mark.
    private async Task RecordWorldAsync()
    {
        await StudentWorldAsync();
        await TestDatabase.ExecuteAsync(
            "update assessment.spot_quizzes set published_at = null where class_id = 98601; "
            + "insert into assessment.spot_quizzes (id, code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, topic, published_at, published_by, deactivated_at, created_by) values "
            + "(998901, 'REC1', 'WKM1', 1, 3, 'Week one', 98601, 1, 'Wudu', timestamptz '2026-11-02 10:00+00', 929111, null, 929111), "
            + "(998902, 'REC2', 'WKM2', 1, 3, 'Week two', 98601, 1, 'Salah', timestamptz '2026-11-09 10:00+00', 929111, null, 929111), "
            + "(998903, 'REC3', 'WKA1', 1, 3, 'Switched off', 98601, 1, 'Wudu', timestamptz '2026-11-09 10:00+00', 929111, now(), 929111), "
            + "(998904, 'REC4', null, 1, 3, 'Own quiz', 98601, 1, 'Wudu', timestamptz '2026-11-09 10:00+00', 929111, null, 929111); "
            + "insert into assessment.spot_quiz_questions (spot_quiz_id, is_arabic, question, option1, option2, answer) "
            + "select q.id, false, 'SECRETQUESTION', 'SECRETOPTION', 'SECRETOTHER', 1 from (values (998901, 3), (998902, 2)) q(id, n), generate_series(1, q.n); "
            + "insert into assessment.spot_quiz_responses (spot_quiz_id, spot_quiz_question_id, token, response, correct_response, is_correct) "
            + $"select 998901, id, {Adil}, 'SECRETCHOSEN', 'a', (row_number() over (order by id) <= 2)::int from assessment.spot_quiz_questions where spot_quiz_id = 998901; "
            + $"update classes.class_attendance set recitation = 5 where token = {Adil} and present = 1");
        await MarkStudentsAsync(98603, 3, [Adil], present: true);
        await TestDatabase.ExecuteAsync($"update classes.class_attendance a set recitation = 7 from classes.class_sessions s where s.id = a.session_id and s.class_id = 98603 and a.token = {Adil}");
    }

    private static string ByNumber(int number, string more = "") => $$"""{"number":{{number}},{{Range}}{{more}}}""";

    private static List<string> KeysOf(JsonNode? node) => [.. node!.AsObject().Select(p => p.Key)];

    private static Task<long> KeptAsync() => MembershipTestKit.CountAsync("platform.report_questions", "true");

    private async Task<int> AskedRecordAsync(int person, string arguments) => (await AnswerAsync(person, Record, arguments))["question"]!.GetValue<int>();

    [Test]
    public async Task TC_REP_R132_01_attendance_mcqs_and_recitation_are_answered_together()
    {
        await RecordWorldAsync();

        var answer = await AnswerAsync(Super, Record, $$"""{"class":"wk-1","student":"yusuf adil",{{Range}}}""");

        Assert.That(answer["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-10-01","to":"2026-12-15"}"""));
        Assert.That(answer["student"]!.ToJsonString(), Is.EqualTo($$"""{"name":"Yusuf Adil","number":{{Adil}},"class":"WK-1","level":"MIQDAD"}"""));
        var attendance = answer["attendance"]!;
        Assert.That((attendance["sessions"]!.GetValue<int>(), attendance["present"]!.GetValue<int>(), attendance["percentage"]!.GetValue<int>()), Is.EqualTo((3, 2, 67)));
        Assert.That(attendance["dates"]!.AsArray().Select(d => d!["present"]!.GetValue<bool>()), Is.EqualTo(PresentPresentAbsent));
        var mcqs = answer["mcqs"]!;
        Assert.That(
            (mcqs["published"]!.GetValue<int>(), mcqs["answered"]!.GetValue<int>(), mcqs["answeredPercentage"]!.GetValue<int>(), mcqs["correct"]!.GetValue<int>(), mcqs["questions"]!.GetValue<int>(), mcqs["score"]!.GetValue<int>()),
            Is.EqualTo((2, 1, 50, 2, 5, 40)));
        Assert.That(mcqs["rows"]![1]!.ToJsonString(), Is.EqualTo("""{"name":"Week one","topic":"Wudu","publishedOn":"2026-11-02","answered":true,"correct":2,"questions":3}"""));
        Assert.That(answer["recitation"]!["total"]!.GetValue<int>(), Is.EqualTo(17));
        Assert.That(answer["recitation"]!["dates"]!.AsArray(), Has.Count.EqualTo(3));
    }

    [Test]
    public async Task TC_REP_R132_02_each_part_is_answered_alone_and_another_part_is_refused()
    {
        await RecordWorldAsync();

        foreach (var part in RecordParts)
        {
            var answer = await AnswerAsync(Super, Record, ByNumber(Adil, $$""","parts":["{{part}}"]"""));

            Assert.That(RecordParts.Where(p => answer[p] is not null), Has.Exactly(1).EqualTo(part), part);
        }

        foreach (var parts in Texts("[]", """["remarks"]""", "\"mcqs\"", "[1]"))
        {
            Assert.That(await RefusalAsync(Super, Record, ByNumber(Adil, $",\"parts\":{parts}")), Is.EqualTo("The argument parts must list attendance, mcqs or recitation"), parts);
        }

        Assert.That(await RefusalAsync(Super, Record, """{"class":"WK-1"}"""), Is.EqualTo("Give a student's name or member number: a record is of one student"));
    }

    [Test]
    public async Task TC_REP_R133_01_the_record_equals_the_students_page_field_by_field()
    {
        await RecordWorldAsync();

        foreach (var student in new[] { Adil, Badr })
        {
            var page = (await kit.SendAsync(Super, HttpMethod.Get, $"/reports/students/{student}/rows?class_id=98601&gender=1&{RangeQuery}")).Json!;
            var answer = await AnswerAsync(Super, Record, ByNumber(student));

            var summary = page["summary"]!;
            var (attendance, mcqs, recitation) = (answer["attendance"]!, answer["mcqs"]!, answer["recitation"]!);
            Assert.That(
                (attendance["sessions"]!.GetValue<int>(), attendance["present"]!.GetValue<int>(), attendance["percentage"]!.GetValue<int>()),
                Is.EqualTo((summary["sessions"]!.GetValue<int>(), summary["present"]!.GetValue<int>(), summary["attendance"]!.GetValue<int>())), $"{student}");
            Assert.That(
                (mcqs["published"]!.GetValue<int>(), mcqs["answered"]!.GetValue<int>(), mcqs["answeredPercentage"]!.GetValue<int>(), mcqs["correct"]!.GetValue<int>(), mcqs["questions"]!.GetValue<int>(), mcqs["score"]!.GetValue<int>()),
                Is.EqualTo((summary["mcqs"]!.GetValue<int>(), summary["mcqsAnswered"]!.GetValue<int>(), summary["mcqAttempted"]!.GetValue<int>(), summary["correct"]!.GetValue<int>(), summary["questions"]!.GetValue<int>(), summary["mcqScore"]!.GetValue<int>())), $"{student}");
            Assert.That(
                attendance["dates"]!.AsArray().Select(d => (d!["date"]!.GetValue<string>(), d["present"]!.GetValue<bool>())),
                Is.EqualTo(page["sessions"]!.AsArray().Select(s => (s!["date"]!.GetValue<string>(), s["present"]!.GetValue<bool>()))), $"{student}");
            Assert.That(
                mcqs["rows"]!.AsArray().Select(r => string.Join('|', McqRowKeys.Select(k => r![k]!.ToJsonString()))),
                Is.EqualTo(page["mcqs"]!.AsArray().Select(r => string.Join('|', McqRowKeys.Select(k => r![k]!.ToJsonString())))), $"{student}");
            var report = (await kit.SendAsync(Super, HttpMethod.Get, "/reports/students?gender=1&" + RangeQuery)).Json!["students"]!.AsArray()
                .Single(s => s!["token"]!.GetValue<string>() == $"{student}")!;
            Assert.That(recitation["total"]!.GetValue<int>(), Is.EqualTo(report["recitation"]!.GetValue<int>()), $"{student}");
            Assert.That(recitation["dates"]?.ToJsonString() ?? "null", Is.EqualTo(page["recited"]?.ToJsonString() ?? "null"), $"{student}");
        }
    }

    [Test]
    public async Task TC_REP_R134_01_each_reader_gets_the_same_yes_or_no_as_the_page()
    {
        await RecordWorldAsync();
        (int Token, int Class, int Gender)[] students = [(Adil, 98601, 1), (Else, 98603, 1), (Lady, 98608, 2)];
        foreach (var reader in new[] { Super, GentsAdmin, LadiesAdmin, Coordinator })
        {
            foreach (var (token, classId, gender) in students)
            {
                var page = await kit.SendAsync(reader, HttpMethod.Get, $"/reports/students/{token}/rows?class_id={classId}&gender={gender}&{RangeQuery}");
                var called = await CallAsync(reader, Record, ByNumber(token));

                Assert.That(!called.IsError, Is.EqualTo(page.Status == HttpStatusCode.OK), $"{reader} {token} {called.Text}");
            }
        }

        // A teacher and a student open no page, and connect no app.
        foreach (var reader in new[] { TeacherAlif, Adil })
        {
            var page = await kit.SendAsync(reader, HttpMethod.Get, $"/reports/students/{Adil}/rows?class_id=98601&gender=1&{RangeQuery}");
            using var client = connector.CreateClient(new() { AllowAutoRedirect = false });
            using var refused = await AllowAsync(client, reader, await AskAsync(client));

            Assert.That((page.Status, refused.StatusCode), Is.EqualTo((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden)), $"{reader}");
        }
    }

    [Test]
    public async Task TC_REP_R135_01_recitation_given_in_a_class_out_of_reach_is_a_total_without_dates_and_is_said()
    {
        await RecordWorldAsync();

        var recitation = (await AnswerAsync(Coordinator, Record, ByNumber(Adil)))["recitation"]!;

        Assert.That(recitation.ToJsonString(), Is.EqualTo($$"""{"total":17,"note":"{{LeftOut}}"}"""));
    }

    [Test]
    public async Task TC_REP_R136_01_unknown_and_out_of_reach_answer_the_same_bytes()
    {
        await RecordWorldAsync();

        async Task<string> RawAsync(string arguments)
        {
            using var client = await ConnectAsync(Coordinator);
            clock.Now += TimeSpan.FromSeconds(3);
            return await PostAsync(client, "tools/call", $$"""{"name":"{{Record}}","arguments":{{arguments}}}""");
        }

        Assert.That(await RawAsync(ByNumber(Else)), Is.EqualTo(await RawAsync(ByNumber(999999))));
        Assert.That(await RawAsync("""{"student":"Hamid Else"}"""), Is.EqualTo(await RawAsync("""{"student":"Nobody Here"}""")));
        Assert.That(await RawAsync("""{"class":"WK-3","student":"Hamid"}"""), Is.EqualTo(await RawAsync("""{"class":"WK-NONE","student":"Hamid"}""")));
        Assert.That(await RefusalAsync(Coordinator, Record, ByNumber(Else)), Is.EqualTo(NoNumber));
    }

    [Test]
    public async Task TC_REP_R137_01_two_students_of_a_name_are_asked_about()
    {
        await RecordWorldAsync();

        var two = await AnswerAsync(Super, Record, """{"student":"yusuf"}""");

        Assert.That(two["question"]!.GetValue<string>(), Is.EqualTo("Which one?"));
        Assert.That(two["matches"]!.ToJsonString(), Is.EqualTo($$"""[{"name":"Yusuf Adil","number":{{Adil}},"class":"WK-1"},{"name":"Yusuf Badr","number":{{Badr}},"class":"WK-1"}]"""));
        Assert.That(two.ToJsonString(), Does.Not.Contain("sessions"));
    }

    [Test]
    public async Task TC_REP_R137_02_one_student_in_two_classes_is_asked_about_never_added_together()
    {
        await RecordWorldAsync();
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, status) values (98603, {Adil}, 'A')");

        var two = await AnswerAsync(Super, Record, ByNumber(Adil));
        var one = await AnswerAsync(Super, Record, ByNumber(Adil, ",\"class\":\"WK-3\""));

        Assert.That(two["matches"]!.AsArray().Select(m => m!["class"]!.GetValue<string>()), Is.EqualTo(Texts("WK-1", "WK-3")).AsCollection);
        Assert.That(one["attendance"]!["sessions"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public async Task TC_REP_R138_01_a_part_with_nothing_has_a_note_and_no_percentage()
    {
        await RecordWorldAsync();

        var none = await AnswerAsync(Super, Record, $$"""{"number":{{Unmarked}},"from":"2020-01-01","to":"2020-02-01"}""");
        var unmarked = await AnswerAsync(Super, Record, ByNumber(Unmarked));

        Assert.That(none["attendance"]!.ToJsonString(), Is.EqualTo("""{"sessions":0,"present":0,"note":"no attendance recorded","dates":[]}"""));
        Assert.That((none["mcqs"], none["recitation"], none["note"]!.GetValue<string>()), Is.EqualTo(((JsonNode?)null, (JsonNode?)null, NoMarks)), "the student's page shows nothing without a mark");
        Assert.That((unmarked["mcqs"], unmarked["recitation"], unmarked["note"]!.GetValue<string>()), Is.EqualTo(((JsonNode?)null, (JsonNode?)null, NoMarks)));
    }

    [Test]
    public async Task TC_REP_R138_02_nothing_on_attendance_has_a_note_and_no_percentage()
    {
        await RecordWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, created_by) "
            + $"values (98601, {TeacherAlif}, '2020-01-05', 1, 'Y', 'Y', 'Y', 'Y', {Super}); "
            + $"insert into classes.class_attendance (session_id, token, present) select id, {Adil}, 1 from classes.class_sessions where class_id = 98601 and conducted_on = '2020-01-05'");

        var marked = await AnswerAsync(Super, Record, $$"""{"number":{{Adil}},"from":"2020-01-01","to":"2020-02-01"}""");

        Assert.That(marked["mcqs"]!.ToJsonString(), Is.EqualTo("""{"published":0,"answered":0,"correct":0,"questions":0,"note":"no MCQ published","rows":[]}"""));
        Assert.That(marked["recitation"]!.ToJsonString(), Is.EqualTo("""{"total":0,"note":"no recitation recorded"}"""));
        Assert.That(marked["note"], Is.Null);
    }

    [Test]
    public async Task TC_REP_R139_01_the_answer_holds_only_what_is_listed()
    {
        await RecordWorldAsync();

        var called = await CallAsync(Super, Record, ByNumber(Adil));

        var answer = called.Json;
        Assert.That(KeysOf(answer), Is.EqualTo(RecordKeys));
        Assert.That(KeysOf(answer["student"]), Is.EqualTo(StudentKeys));
        Assert.That(KeysOf(answer["attendance"]), Is.EqualTo(AttendanceKeys));
        Assert.That(KeysOf(answer["mcqs"]), Is.EqualTo(McqKeys));
        Assert.That(KeysOf(answer["mcqs"]!["rows"]![0]), Is.EqualTo(McqRowKeys));
        Assert.That(KeysOf(answer["recitation"]), Is.EqualTo(RecitationKeys));
        Assert.That(called.Text, Does.Not.Contain("SECRET").And.Not.Contain("998901").And.Not.Contain("@"));
    }

    [Test]
    public async Task TC_REP_R132_03_a_long_record_comes_in_parts_of_200()
    {
        await RecordWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, arabic_conducted, aqaed_conducted, ahkam_conducted, akhlaq_conducted, created_by) "
            + $"select 98601, {TeacherAlif}, date '2024-01-01' + g, 1, 'Y', 'Y', 'Y', 'Y', {Super} from generate_series(1, 201) g; "
            + $"insert into classes.class_attendance (session_id, token, present) select id, {Adil}, 1 from classes.class_sessions where class_id = 98601 and conducted_on < date '2025-01-01'");
        var long_ = $$"""{"number":{{Adil}},"from":"2024-01-01","to":"2024-12-31"}""";

        var first = await AnswerAsync(Super, Record, long_);
        var next = await AnswerAsync(Super, Record, long_[..^1] + ",\"offset\":200}");

        Assert.That((first["attendance"]!["dates"]!.AsArray().Count, first["nextOffset"]!.GetValue<int>()), Is.EqualTo((200, 200)));
        Assert.That((next["attendance"]!["dates"]!.AsArray().Count, next["nextOffset"], next["question"]), Is.EqualTo((1, (JsonNode?)null, (JsonNode?)null)));
        Assert.That(await KeptAsync(), Is.EqualTo(1), "kept at the first part only");
    }

    [Test]
    public async Task TC_REP_R140_01_a_question_about_one_student_is_kept_once_by_number_and_never_by_name()
    {
        await RecordWorldAsync();

        var first = await AskedRecordAsync(Super, $$"""{"student":"Yusuf Adil",{{Range}},"parts":["attendance"]}""");
        var again = await AskedRecordAsync(Super, ByNumber(Adil, ",\"parts\":[\"attendance\"]"));
        await AnswerAsync(Super, Tool, StudentArgs(null, "Yusuf Adil", "," + Range));

        Assert.That(again, Is.EqualTo(first));
        var kept = await TestDatabase.ScalarAsync<string>("select string_agg(q::text, ';') from platform.report_questions q", TestDatabase.OwnerConnection);
        Assert.That(await KeptAsync(), Is.EqualTo(1), kept);
        Assert.That(kept, Does.Contain($"{Adil}").And.Contain("98601").And.Contain("2026-10-01").And.Not.Contain("Yusuf"));
    }

    [Test]
    public async Task TC_REP_R140_02_a_classs_attendance_a_which_one_and_a_refusal_are_not_kept()
    {
        await RecordWorldAsync();

        await AnswerAsync(Super, Tool, StudentArgs("WK-1", null, "," + Range));
        await AnswerAsync(Super, Tool, StudentArgs(null, "yusuf"));
        await AnswerAsync(Super, Record, """{"student":"yusuf"}""");
        await RefusalAsync(Super, Record, ByNumber(999999));

        Assert.That(await KeptAsync(), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R140_03_a_kept_question_is_listed_by_number_and_is_opened_only_in_the_ai_app()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Super, ByNumber(Adil));
        await AnswerAsync(Super, Record, $$"""{"number":{{Badr}},"parts":["mcqs"]}""");

        var listed = (await AnswerAsync(Super, "latest_questions"))["questions"]!.AsArray();
        var route = (await kit.SendAsync(Super, HttpMethod.Get, "/report-questions")).Json!["questions"]!.AsArray();
        var opened = await kit.SendAsync(Super, HttpMethod.Get, $"/saved-reports/asked-{number}");
        var definition = await kit.SendAsync(Super, HttpMethod.Get, $"/saved-reports/asked-{number}/definition");
        var saved = await kit.SendAsync(Super, HttpMethod.Post, $"/report-questions/asked-{number}/save", """{"shortName":"adil"}""");

        Assert.That(listed.Select(q => q!["title"]!.GetValue<string>()), Is.EqualTo(Texts($"Student {Badr}, WK-1", $"Student {Adil}, WK-1")).AsCollection);
        Assert.That(listed.Select(q => q!["description"]!.GetValue<string>()), Is.EqualTo(Texts("MCQs. Last 30 days", "Attendance, MCQs and recitation. 2026-10-01 to 2026-12-15")).AsCollection);
        Assert.That(listed.Select(q => q!["canSave"]!.GetValue<bool>()), Is.All.True);
        Assert.That(route.Select(q => q!["canSave"]!.GetValue<bool>()), Is.All.False);
        Assert.That((opened.Status, opened.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, AskAgain)));
        Assert.That((definition.Status, definition.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, AskAgain)));
        Assert.That((saved.Status, saved.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, AskAgain)));

        await TestDatabase.ExecuteAsync("update classes.classes set status = 'I' where id = 98601");
        Assert.That((await AnswerAsync(Super, "latest_questions"))["questions"]![0]!["title"]!.GetValue<string>(), Is.EqualTo($"Student {Badr}"), "a class out of reach is not named");
        Assert.That((await kit.SendAsync(Super, HttpMethod.Delete, $"/report-questions/asked-{number}")).Status, Is.EqualTo(HttpStatusCode.NoContent));
    }

    [Test]
    public async Task TC_REP_R141_01_a_question_about_a_student_is_saved_and_run_by_its_short_name()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Super, ByNumber(Adil, ",\"parts\":[\"mcqs\"]"));

        var saved = await AnswerAsync(Super, "save_question", $$"""{"question":{{number}},"shortName":"my-adil"}""");
        var run = await AnswerAsync(Super, "run_saved", """{"name":"MY-ADIL"}""");

        Assert.That(saved["shortName"]!.GetValue<string>(), Is.EqualTo("my-adil"));
        Assert.That(run["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-10-01","to":"2026-12-15"}"""));
        Assert.That((run["student"]!["number"]!.GetValue<int>(), run["mcqs"]!["published"]!.GetValue<int>(), run["attendance"]), Is.EqualTo((Adil, 2, (JsonNode?)null)));
        Assert.That(run["saved"]!.GetValue<string>(), Is.EqualTo("Your own saved question"));
        Assert.That(await RefusalAsync(Super, "run_saved", """{"name":"my-adil","gender":1}"""), Is.EqualTo("A question about a student takes no gender"));
        Assert.That(await RefusalAsync(Super, "save_question", $$"""{"question":{{number}},"shortName":"other","title":"Adil"}"""), Is.EqualTo("A saved question about a student has no title: give shortName only"));
        Assert.That(await RefusalAsync(Super, "run_saved", """{"name":"nothing"}"""), Does.EndWith("The names there are: my-adil"));
    }

    [Test]
    public async Task TC_REP_R141_02_days_take_the_place_of_the_dates_and_a_name_is_one_across_both_kinds()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Super, ByNumber(Adil));
        var other = await AskedRecordAsync(Super, ByNumber(Badr));
        var report = (await AnswerAsync(Super, "save_question", """{"columns":["class"],"shortName":"taken"}"""))["key"]!.GetValue<string>();

        await AnswerAsync(Super, "save_question", $$"""{"question":{{number}},"shortName":"week","days":7}""");
        var run = await AnswerAsync(Super, "run_saved", $$"""{"question":{{number}}}""");

        Assert.That(run["period"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-12-09","to":"2026-12-15"}"""));
        Assert.That(await RefusalAsync(Super, "save_question", $$"""{"question":{{other}},"shortName":"Taken"}"""), Is.EqualTo("You already use the short name Taken"));
        Assert.That(await RefusalAsync(Super, "save_question", $$"""{"question":{{other}},"shortName":"week"}"""), Is.EqualTo("You already use the short name week"));
        Assert.That(await RefusalAsync(Super, "save_question", """{"columns":["class"],"shortName":"week"}"""), Is.EqualTo("You already use the short name week"));
        var renamed = await kit.SendAsync(Super, HttpMethod.Put, $"/saved-reports/{report}/short-name", """{"shortName":"week"}""");
        Assert.That((renamed.Status, renamed.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "You already use the short name week")));

        // The dates were replaced, so the same dates asked again are another question.
        Assert.That(await AskedRecordAsync(Super, ByNumber(Adil)), Is.Not.EqualTo(number));
    }

    [Test]
    public async Task TC_REP_R142_01_a_saved_question_about_a_student_stays_with_who_saved_it()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Super, ByNumber(Adil));
        await AnswerAsync(Super, "save_question", $$"""{"question":{{number}},"shortName":"mine"}""");

        var shared = await kit.SendAsync(Super, HttpMethod.Put, $"/saved-reports/asked-{number}/sharing", """{"shared":true}""");
        var removed = await kit.SendAsync(GentsAdmin, HttpMethod.Delete, $"/report-questions/asked-{number}");

        Assert.That((shared.Status, removed.Status), Is.EqualTo((HttpStatusCode.NotFound, HttpStatusCode.NotFound)));
        Assert.That((await AnswerAsync(GentsAdmin, "latest_questions"))["questions"]!.AsArray(), Is.Empty);
        Assert.That(await RefusalAsync(GentsAdmin, "run_saved", """{"name":"mine"}"""), Is.EqualTo("There is no saved question mine. None is saved yet."));
        Assert.That(await RefusalAsync(GentsAdmin, "run_saved", $$"""{"question":{{number}}}"""), Is.EqualTo("Question not found"));
        Assert.That(await MembershipTestKit.CountAsync("platform.made_reports", "true"), Is.Zero);
    }

    [Test]
    public async Task TC_REP_R143_01_a_kept_question_run_again_asks_the_reach_of_now()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Coordinator, ByNumber(Adil));
        await TestDatabase.ExecuteAsync("update classes.classes set city = 'Else' where id = 98601");

        Assert.That(await RefusalAsync(Coordinator, "run_saved", $$"""{"question":{{number}}}"""), Is.EqualTo(NoNumber));
    }

    [Test]
    public async Task TC_REP_R144_01_the_run_log_says_the_class_and_neither_it_nor_the_logs_the_student()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Super, $$"""{"student":"Yusuf Adil",{{Range}}}""");
        await AnswerAsync(Super, "save_question", $$"""{"question":{{number}},"shortName":"mine"}""");
        await AnswerAsync(Super, "run_saved", """{"name":"mine"}""");

        Assert.That(
            await LogAsync("concat_ws(':', report_key, kind, coalesce(class_id::text, '-'), rows, app)"),
            Is.EqualTo($":record:98601:1:{App};:save:-:1:{App};:run:98601:1:{App}"));
        var rows = await TestDatabase.ScalarAsync<string>("select string_agg(row_to_json(r)::text, '') from platform.report_runs r", TestDatabase.OwnerConnection);
        Assert.That(rows, Does.Not.Contain("Yusuf").And.Not.Contain($"{Adil}"));
        Assert.That(logged, Has.None.Contains("Yusuf"));
        Assert.That(logged, Has.None.Contains($"{Adil}"));
    }

    [Test]
    public async Task TC_REP_R144_02_no_record_leaves_when_the_run_log_cannot_be_written()
    {
        await RecordWorldAsync();
        var number = await AskedRecordAsync(Super, ByNumber(Adil));
        await TestDatabase.ExecuteAsync("alter table platform.report_runs rename to report_runs_away");
        try
        {
            Assert.That(await RefusalAsync(Super, Record, ByNumber(Adil)), Is.EqualTo("Something went wrong. Please try again."));
            Assert.That(await RefusalAsync(Super, "run_saved", $$"""{"question":{{number}}}"""), Is.EqualTo("Something went wrong. Please try again."));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.report_runs_away rename to report_runs");
        }
    }

    [Test]
    public async Task TC_REP_R140_04_erasing_a_students_account_removes_the_questions_that_hold_their_number()
    {
        await TestDeletionKit.ResetAsync();
        using var deletions = new TestDeletionKit(new FakeFirebase());
        await TestDeletionKit.AddAdminAsync();
        await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Target, TestDeletionKit.TargetMobile, []);
        var other = await TestDeletionKit.AddFullMemberAsync(TestDeletionKit.Bystander, TestDeletionKit.BystanderMobile, []);
        await using var source = NpgsqlDataSource.Create(TestDatabase.AppConnection);
        foreach (var student in new[] { TestDeletionKit.Target, TestDeletionKit.Bystander })
        {
            await MadeReports.KeepQuestionAsync(source, other, App, $$"""{"student":{{student}},"classId":1,"parts":["mcqs"]}""", null, null, null, DateTimeOffset.UnixEpoch, CancellationToken.None);
        }

        var reply = await deletions.CompleteAsync(TestDeletionKit.Admin, await TestDeletionKit.AddRequestAsync(TestDeletionKit.Target));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(
            await TestDatabase.ScalarAsync<string>("select string_agg(definition->>'student', ',') from platform.report_questions", TestDatabase.OwnerConnection),
            Is.EqualTo($"{TestDeletionKit.Bystander}"));
    }

    [Test]
    public async Task TC_REP_R121_02_an_mcq_without_questions_is_left_out_for_who_only_manages_and_kept_for_a_report_reader()
    {
        await McqWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order) values ('WKA9', 1, 2, 'Tp', 'S', 'L', 'Nothing asked yet', 9)");

        foreach (var arguments in new[] { """{"level":"ABUZAR"}""", """{"class":"WK-2"}""" })
        {
            Assert.That(McqNames((await AnswerAsync(Badr, Mcqs, arguments))["mcqs"]!.AsArray().Select(m => m!)), Has.No.Member("WKA9").And.No.Member("Nothing asked yet"), arguments);
            Assert.That(McqNames((await AnswerAsync(Super, Mcqs, arguments))["mcqs"]!.AsArray().Select(m => m!)), Has.Member("WKA9").Or.Member("Nothing asked yet"), arguments);
        }
    }
}
