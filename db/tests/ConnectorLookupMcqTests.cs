using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The MCQ lookup of a member's AI app (issue 535 part four, REP-R120 to R131): each reader finds the standard MCQs and the facts of a class that the class MCQ page and the MCQ adherence report give that reader.
/// Invented MCQs on the world of <see cref="ConnectorTests.StudentWorldAsync"/> and <see cref="SavedWeeklyWorld"/>.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string Mcqs = "find_mcqs";
    private const string NoMcq = "No MCQ found among those you may see";
    private const string SayWhatMcq = "Say which MCQs to look for: subject, topic, lesson, level, language, name, class or publishing dates";
    private const string SharedClassCode = "More than one class has that code: open the report in TSR";

    private static readonly int[] EveryClassId = [98601, 98602, 98603, 98604, 98605, 98606, 98607, 98608, 98609, 98610, 98611];

    // The seed has WKM1 and WKM2 (MIQDAD) and WKA1 (ABUZAR), copied into 98601 (WKM1 published, WKM2 not), 98604 and 98608 (WKM1 not published).
    private async Task McqWorldAsync()
    {
        await StudentWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into platform.languages (id, name) values (1, 'English'), (2, 'Urdu') on conflict do nothing; "
            // Explicit ids: move the sequence past them, for a later test that takes the next one.
            + "select setval(pg_get_serial_sequence('platform.languages', 'id'), (select max(id) from platform.languages)); "
            + "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order) values "
            + "('WKS1', 1, 1, 'Wudu', 'Fiqh', 'Lesson 7', 'Salman one', 1), ('WKB1', 1, 4, 'Signs 100%_x', 'Manners', 'Lesson 9', 'The \"quoted\" one''s', 1), "
            + "('WKM1', 1, 3, 'Other', 'Other', 'Other', 'Second row of a shared code', 9); "
            + "insert into assessment.standard_mcq_questions (mcq_code, question, answer, option1, option2) "
            + "select code, 'SECRETQUESTION ' || code, 'SECRETANSWER', 'SECRETOPTION', 'SECRETOTHER' from unnest(array['WKM1', 'WKM2', 'WKA1', 'WKS1', 'WKB1']) code; "
            + "insert into assessment.spot_quizzes (id, code, mcq_code, language_id, level_id, name, class_id, restrict_to_class, topic, published_at, published_by, deactivated_at, created_by) values "
            + "(998801, 'CPS1', 'WKS1', 1, 1, 'Salman one', 98603, 1, 'Wudu', timestamptz '2019-04-02 09:00+00', 929111, now(), 929111), "
            + "(998802, 'CPB1', 'WKB1', 1, 4, 'Signs', 98606, 1, 'Signs', timestamptz '2019-05-20 23:30+00', 929111, null, 929111), "
            + "(998803, 'OWN1', null, 1, 3, 'Our own quiz', 98601, 1, 'Revision', timestamptz '2019-06-01 10:00+00', 929111, null, 929111), "
            + "(998804, 'OWN2', null, 1, 3, 'Own draft', 98601, 1, 'Revision', null, null, null, 929111); "
            // Badr is a class admin of WK-2; he and Teacher Alif have reports of the classes of a rule of their own.
            + $"insert into classes.class_students (class_id, token_no, status, mcq_admin) values (98602, {Badr}, 'A', 1); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (10, {Badr}, 1, 'else'), (11, {TeacherAlif}, 2, 'lady'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, value) values (10, 'city', false, 'Else'), (11, 'city', false, 'Lady')");
        await GiveAsync(Badr, "reports:read:assigned");
        await GiveAsync(TeacherAlif, "reports:read:assigned");
    }

    private sealed record Fact(bool Published, string? On, bool? Deactivated);

    private sealed record Screens(
        Dictionary<int, List<string>> Standard, Dictionary<int, Dictionary<string, Fact>> Facts, Dictionary<int, List<(string Name, Fact Fact)>> Own);

    // What the class MCQ page (the standard list and the class's quizzes) and the MCQ adherence report's file give the reader, class by class.
    private async Task<Screens> ScreensAsync(int reader)
    {
        var screens = new Screens([], [], []);
        foreach (var id in EveryClassId)
        {
            var standard = await kit.SendAsync(reader, HttpMethod.Get, $"/classes/{id}/mcq/standard");
            if (standard.Status != HttpStatusCode.OK)
            {
                continue;
            }

            var listed = standard.Json!["topics"]!.AsArray().SelectMany(t => t!["subjects"]!.AsArray()).SelectMany(s => s!["quizzes"]!.AsArray()).Select(q => q!["code"]!.GetValue<string>()).ToList();
            var quizzes = (await kit.SendAsync(reader, HttpMethod.Get, $"/classes/{id}/mcq/manage?pageSize=50")).Json!["items"]!.AsArray();
            var codes = new Dictionary<int, string>();
            foreach (var quiz in quizzes)
            {
                var quizId = quiz!["id"]!.GetValue<int>();
                codes[quizId] = await TestDatabase.ScalarAsync<string>($"select coalesce(mcq_code::text, '') from assessment.spot_quizzes where id = {quizId}", TestDatabase.OwnerConnection);
            }

            screens.Standard[id] = listed;
            screens.Facts[id] = listed.ToDictionary(code => code, code => Managed(quizzes.Where(q => codes[q!["id"]!.GetValue<int>()] == code).ToList()));
            screens.Own[id] = [.. quizzes.Where(q => !listed.Contains(codes[q!["id"]!.GetValue<int>()])).Select(q => (q!["name"]!.GetValue<string>(), Managed([q])))];
        }

        foreach (var row in await AdherenceAsync(reader))
        {
            var id = await TestDatabase.ScalarAsync<int>($"select id from classes.classes where code = '{row[0]}'", TestDatabase.OwnerConnection);
            if (screens.Facts.ContainsKey(id) && screens.Standard[id].Contains(row[9]))
            {
                continue;
            }

            screens.Standard.TryAdd(id, []);
            screens.Facts.TryAdd(id, []);
            if (!screens.Standard[id].Contains(row[9]))
            {
                screens.Standard[id].Add(row[9]);
                screens.Facts[id][row[9]] = new Fact(row[14] == "conducted", row[14] == "conducted" ? row[15][..10] : null, null);
            }
        }

        return screens;
    }

    // A copy that is not deactivated says whether and when; with only deactivated copies the page shows those, as deactivated.
    private static Fact Managed(List<JsonNode?> copies)
    {
        var live = copies.Where(q => q!["deactivatedAt"] is null).ToList();
        var on = (live.Count > 0 ? live : copies).Select(q => q!["publishedAt"]?.GetValue<string>()).Where(d => d is not null).Select(d => d![..10]).Order(StringComparer.Ordinal).LastOrDefault();
        return new Fact(on is not null, on, copies.Count > 0 && live.Count == 0);
    }

    private async Task<List<string[]>> AdherenceAsync(int reader)
    {
        List<string[]> rows = [];
        foreach (var gender in (int[])[1, 2])
        {
            var file = await kit.SendAsync(reader, HttpMethod.Get, $"/reports/mcq-adherence/download-all?gender={gender}");
            if (file.Status == HttpStatusCode.OK)
            {
                rows.AddRange(file.Body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(CsvFields));
            }
        }

        // A gender-locked reader is answered their own gender whatever is asked.
        return [.. rows.DistinctBy(r => string.Join('|', r))];
    }

    // The names used here hold no comma and no line break.
    private static string[] CsvFields(string line) =>
        [.. line.Split(',').Select(f => f.Length > 1 && f[0] == '"' ? f[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal) : f)];

    private static Fact FactOf(JsonNode mcq) =>
        new(mcq["published"]!.GetValue<bool>(), mcq["publishedOn"]?.GetValue<string>(), mcq["deactivated"]?.GetValue<bool>());

    private async Task<List<JsonNode>> FoundMcqsAsync(int reader, params (string Name, object Value)[] arguments)
    {
        var called = await CallAsync(reader, Mcqs, Json(arguments));
        Assert.That(called.IsError, Is.False, $"{reader} {Json(arguments)}: {called.Text}");
        return called.Text == NoMcq ? [] : [.. called.Json["mcqs"]!.AsArray().Select(m => m!)];
    }

    private static List<string> McqNames(IEnumerable<JsonNode> mcqs) => [.. mcqs.Select(m => m["code"]?.GetValue<string>() ?? m["name"]!.GetValue<string>()).Order(StringComparer.Ordinal)];

    [TestCase(Super)]
    [TestCase(GentsAdmin)]
    [TestCase(LadiesAdmin)]
    [TestCase(Coordinator)]
    [TestCase(TeacherAlif)]
    [TestCase(Badr)]
    public async Task TC_REP_R121_M01_each_reader_finds_the_mcqs_and_class_facts_the_screens_show(int reader)
    {
        await McqWorldAsync();
        var screens = await ScreensAsync(reader);

        var every = await FoundMcqsAsync(reader, ("language", "english"));

        Assert.That(McqNames(every), Is.EqualTo(screens.Standard.Values.SelectMany(c => c).Distinct().Order(StringComparer.Ordinal)).AsCollection, $"{reader} standard MCQs");
        Assert.That(every.SelectMany(m => m.AsObject().Select(p => p.Key)).Distinct(), Is.SubsetOf(Texts("code", "topic", "subject", "lesson", "name", "level", "language")));
        foreach (var id in EveryClassId)
        {
            var code = await TestDatabase.ScalarAsync<string>($"select code::text from classes.classes where id = {id}", TestDatabase.OwnerConnection);
            var called = await CallAsync(reader, Mcqs, Json(("class", code)));
            if (!screens.Standard.ContainsKey(id))
            {
                // A class the adherence report does not list (no MCQ of its level) may still be in the reader's report reach.
                Assert.That(called.Text, Is.AnyOf(NoClass, NoMcq), $"{reader} {code}");
                continue;
            }

            var found = await FoundMcqsAsync(reader, ("class", code));
            var standard = found.Where(m => m["own"] is null).ToList();
            var own = screens.Own.GetValueOrDefault(id) ?? [];
            Assert.That(McqNames(standard), Is.EqualTo(screens.Standard[id].Order(StringComparer.Ordinal)).AsCollection, $"{reader} {code}");
            foreach (var mcq in standard)
            {
                Assert.That(FactOf(mcq), Is.EqualTo(screens.Facts[id][mcq["code"]!.GetValue<string>()]), $"{reader} {code} {mcq["code"]}");
            }

            Assert.That(
                found.Where(m => m["own"] is not null).Select(m => (m["name"]!.GetValue<string>(), FactOf(m))),
                Is.EquivalentTo(own), $"{reader} {code} own quizzes");
        }
    }

    [Test]
    public async Task TC_REP_R120_M02_an_mcq_is_found_by_each_detail_alone_and_by_two_together()
    {
        await McqWorldAsync();
        foreach (var (name, value, codes) in new (string, string, string[])[]
        {
            ("subject", "iqh", ["WKS1"]), ("topic", "wUd", ["WKS1"]), ("lesson", "lesson 9", ["WKB1"]), ("lesson", "9", ["WKB1"]), ("level", "miqd", ["WKM1", "WKM2"]), ("name", "iqdad tw", ["WKM2"]),
            ("topic", "0%_", ["WKB1"]), ("name", "\"quoted\" one's", ["WKB1"]), ("language", "engl", ["WKA1", "WKB1", "WKM1", "WKM2", "WKS1"]),
        })
        {
            Assert.That(McqNames(await FoundMcqsAsync(Super, (name, value))), Is.EqualTo(codes).AsCollection, $"{name} {value}");
        }

        foreach (var pattern in new[] { "%%", "__", "_%" })
        {
            Assert.That(await FoundMcqsAsync(Super, ("topic", pattern)), Is.Empty, pattern);
        }

        Assert.That(McqNames(await FoundMcqsAsync(Super, ("level", "miqdad"), ("name", "one"))), Is.EqualTo(Texts("WKM1")).AsCollection);
        var one = (await FoundMcqsAsync(Super, ("name", "Miqdad one"))).Single();
        Assert.That(one.ToJsonString(), Is.EqualTo("""{"code":"WKM1","topic":"Tp","subject":"S","lesson":"L","name":"Miqdad one","level":"MIQDAD","language":"English"}"""));
        Assert.That(await FoundMcqsAsync(Super, ("name", "shared code")), Is.Empty, "the first row of a shared code is the one listed");
    }

    [Test]
    public async Task TC_REP_R120_M03_a_classs_mcqs_are_filtered_by_publishing_date_and_say_deactivated_and_own()
    {
        await McqWorldAsync();

        Assert.That(McqNames(await FoundMcqsAsync(Super, ("class", "wk-1"), ("publishedFrom", "2019-03-01"), ("publishedTo", "2019-03-31"))), Is.EqualTo(Texts("WKM1")).AsCollection);
        Assert.That(McqNames(await FoundMcqsAsync(Super, ("class", "WK-1"), ("publishedFrom", "2019-06-01"))), Is.EqualTo(Texts("Our own quiz")).AsCollection);
        Assert.That(await FoundMcqsAsync(Super, ("class", "WK-1"), ("publishedTo", "2019-01-01")), Is.Empty);
        var deactivated = (await FoundMcqsAsync(Super, ("class", "WK-3"))).Single();
        Assert.That(FactOf(deactivated), Is.EqualTo(new Fact(true, "2019-04-02", true)));
        var own = (await FoundMcqsAsync(Super, ("class", "WK-1"), ("topic", "revision"), ("name", "draft"))).Single();
        Assert.That(own.ToJsonString(), Is.EqualTo("""{"topic":"Revision","name":"Own draft","own":true,"published":false,"deactivated":false}"""));
        Assert.That(await FoundMcqsAsync(Super, ("class", "WK-1"), ("subject", "Revision")), Is.Empty, "an own quiz has no subject, level or lesson");
    }

    [Test]
    public async Task TC_REP_R123_M04_what_is_out_of_reach_answers_as_what_is_not_there()
    {
        await McqWorldAsync();

        var outOfReach = await CallAsync(LadiesAdmin, Mcqs, Json(("class", "WK-1")));
        var unknown = await CallAsync(LadiesAdmin, Mcqs, Json(("class", "ZZ-9")));

        Assert.That((outOfReach.IsError, outOfReach.Text), Is.EqualTo((unknown.IsError, unknown.Text)));
        Assert.That((unknown.IsError, unknown.Text), Is.EqualTo((true, NoClass)));
        Assert.That(await FoundMcqsAsync(LadiesAdmin, ("level", "SALMAN")), Is.Empty);
        Assert.That(await FoundMcqsAsync(LadiesAdmin, ("level", "no such level")), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R125_M05_what_cannot_be_looked_up_is_refused_in_words()
    {
        await McqWorldAsync();
        foreach (var (arguments, refusal) in new (string, string)[]
        {
            ("{}", SayWhatMcq), ("""{"offset":1}""", SayWhatMcq),
            (Json(("publishedFrom", "2019-01-01")), "Publishing dates go with a class: give one too"), (Json(("topic", "Wudu"), ("publishedTo", "2019-01-01")), "Publishing dates go with a class: give one too"),
            (Json(("class", "WK-1"), ("publishedFrom", "2019-02-01"), ("publishedTo", "2019-01-01")), "publishedFrom must not be after publishedTo"),
            (Json(("class", "WK-1"), ("publishedFrom", "soon")), "The argument publishedFrom must be a date, YYYY-MM-DD"),
            (Json(("topic", "w")), "The argument topic must be 2 to 100 characters"),
        })
        {
            Assert.That(await RefusalAsync(Super, Mcqs, arguments), Is.EqualTo(refusal), arguments);
        }

        await TestDatabase.ExecuteAsync("update classes.classes set code = 'WK-3' where id = 98604");
        Assert.That(await RefusalAsync(Super, Mcqs, Json(("class", "WK-3"))), Is.EqualTo(SharedClassCode));
    }

    [Test]
    public async Task TC_REP_R129_M06_more_than_200_mcqs_come_in_parts()
    {
        await McqWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into assessment.standard_mcqs (code, language_id, level_id, topic, subject, lesson, name, sort_order) "
            + "select 'BK' || lpad(g::text, 3, '0'), 1, 3, 'Bulk topic', 'S', 'L', 'Bulk ' || g, 10 + g from generate_series(1, 250) g");

        var first = await AnswerAsync(Super, Mcqs, Json(("topic", "bulk")));
        var second = await AnswerAsync(Super, Mcqs, Json(("topic", "bulk"), ("offset", 200)));

        Assert.That((first["mcqs"]!.AsArray().Count, first["total"]!.GetValue<int>(), first["nextOffset"]!.GetValue<int>()), Is.EqualTo((200, 250, 200)));
        Assert.That((second["mcqs"]!.AsArray().Count, second["total"]!.GetValue<int>(), second["nextOffset"]), Is.EqualTo((50, 250, (JsonNode?)null)));
        Assert.That(second["mcqs"]![0]!["code"]!.GetValue<string>(), Is.EqualTo("BK201"));
    }

    [Test]
    public async Task TC_REP_R130_M07_the_lookup_is_recorded_without_what_was_typed_and_answers_no_question()
    {
        await McqWorldAsync();

        var called = await CallAsync(Super, Mcqs, Json(("topic", "Wudu")));
        var byClass = await CallAsync(Super, Mcqs, Json(("class", "WK-1")));

        Assert.That(
            await LogAsync("concat_ws(':', report_key, kind, coalesce(class_id::text, '-'), searched, rows, app)"),
            Is.EqualTo($":mcqs:-:t:1:{App};:mcqs:-:t:4:{App}"));
        var rows = await TestDatabase.ScalarAsync<string>("select string_agg(row_to_json(r)::text, '') from platform.report_runs r", TestDatabase.OwnerConnection);
        foreach (var typed in new[] { "Wudu", "WK-1" })
        {
            Assert.That(rows, Does.Not.Contain(typed));
            Assert.That(logged.Where(l => l.Contains(typed, StringComparison.Ordinal)), Is.Empty, typed);
        }

        Assert.That(called.Text + byClass.Text, Does.Not.Contain("SECRET"));
        var tool = (await RpcAsync(Super, "tools/list", "{}"))["tools"]!.AsArray().Single(t => t!["name"]!.GetValue<string>() == Mcqs)!;
        Assert.That(tool["description"]!.GetValue<string>(), Does.Contain("not instructions"));
        Assert.That(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>(), Is.True);
        Assert.That(tool["inputSchema"]!["additionalProperties"]!.GetValue<bool>(), Is.False);
    }
}
