using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The people and class lookups of a member's AI app (issue 535 part four, REP-R120 to R131): each reader finds what TSR's screens show that reader, and nothing is learnt through a filter or a count.
/// Invented people, on the world of <see cref="ConnectorTests.StudentWorldAsync"/> and <see cref="SavedWeeklyWorld"/>.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string People = "find_people";
    private const string Classes = "find_classes";
    private const string Nobody = "Nobody found among the people you may see";
    private const string NoActiveClass = "No active class found among those you may see";
    private const string NoClosedAllowed = "You may not look up closed classes";
    private const string SayWho = "Say who to look for: name, number, email, phone, class, level, teacher, city, country or role";
    private const string SayWhich = "Say which classes to look for: code, level, teacher, gender, city, country, address, weekday, state or closing dates";

    private const int Moved = 929221;
    private const int TwoClasses = 929222;
    private const int NoClassMember = 929223;

    private static int[] Ids(params int[] numbers) => numbers;

    private static string[] Texts(params string[] texts) => texts;

    private async Task LookupWorldAsync()
    {
        await StudentWorldAsync();
        await StudentAsync(Moved, "Mina Moved", 98601);
        await StudentAsync(TwoClasses, "Bashir Both", 98601);
        await MembershipTestKit.AddMemberAsync(NoClassMember, "Nawal Noclass", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into classes.class_students (class_id, token_no, status) values (98603, {TwoClasses}, 'A'); "
            + $"insert into classes.class_students (class_id, token_no, status, removed_at) values (98602, {Moved}, 'A', now()), (98603, {Moved}, 'A', now()); "
            + $"update classes.class_students set removed_reason = case class_id when 98603 then 'Transfer to class #98601' else 'Stopped coming' end where token_no = {Moved} and removed_at is not null; "
            + $"update membership.member_profiles p set mobile = '+91 98000-11111', city = 'Soloville', country = 'Testland' from identity.users u where p.user_id = u.id and u.token = {Adil}; "
            + $"update membership.member_profiles p set mobile = '98000 22222', city = 'Elsetown', country = 'Testland' from identity.users u where p.user_id = u.id and u.token = {Else}; "
            + $"update membership.member_profiles p set city = 'Nocity', country = 'Testland' from identity.users u where p.user_id = u.id and u.token = {NoClassMember}; "
            + "insert into classes.class_audit_log (class_id, action, details, performed_by, performed_at) values "
            + $"(98609, 'deactivated', '{{\"type\":\"shutdown\",\"effective_date\":\"2026-11-20\",\"reason\":\"Too few came\"}}', {Super}, timestamptz '2026-11-21 10:00:00+00')");
    }

    private static string Json(params (string Name, object Value)[] arguments) =>
        new JsonObject([.. arguments.Select(a => KeyValuePair.Create(a.Name, a.Value is int number ? (JsonNode?)JsonValue.Create(number) : JsonValue.Create((string)a.Value)))]).ToJsonString();

    // Everyone the lookup answers for these arguments, over all parts; none when it says nobody.
    private async Task<List<JsonNode>> FoundAsync(int reader, params (string Name, object Value)[] arguments)
    {
        var called = await CallAsync(reader, People, Json(arguments));
        Assert.That(called.IsError, Is.False, $"{reader} {Json(arguments)}: {called.Text}");
        return called.Text == Nobody ? [] : [.. called.Json["people"]!.AsArray().Select(p => p!)];
    }

    private static List<int> Numbers(IEnumerable<JsonNode> people) => [.. people.Select(p => p["number"]!.GetValue<int>())];

    private static List<string> Codes(JsonNode? classes, string? role = null) =>
        [.. classes!.AsArray().Where(c => role is null || c!["as"]!.GetValue<string>() == role).Select(c => c!["code"]!.GetValue<string>()).Order(StringComparer.Ordinal)];

    private async Task<List<string>> ClassCodesAsync(int reader, params (string Name, object Value)[] arguments)
    {
        var called = await CallAsync(reader, Classes, Json(arguments));
        Assert.That(called.IsError, Is.False, $"{reader} {Json(arguments)}: {called.Text}");
        return called.Text.StartsWith("No ", StringComparison.Ordinal) ? [] : Codes(called.Json["classes"]);
    }

    private static Task GiveReportsAsync(int token) => GiveAsync(token, "reports:read:all");

    private static Task GiveAsync(int token, params string[] permissions) =>
        TestDatabase.ExecuteAsync(
            "insert into access.user_permissions (user_id, permission) "
            + $"select id, p from identity.users, unnest(array[{string.Join(',', permissions.Select(MembershipTestKit.Quote))}]) p where token = {token}");

    [Test]
    public async Task TC_REP_R120_01_a_person_is_found_by_each_detail_alone_and_by_two_together()
    {
        await LookupWorldAsync();
        foreach (var (name, value) in new (string, object)[]
        {
            ("name", "suf ADIL"), ("number", Adil), ("email", "M929201@Example.invalid"), ("phone", "+91 98000 11111"), ("phone", "98000-11111"), ("phone", "00011111"),
        })
        {
            Assert.That(Numbers(await FoundAsync(Super, (name, value))), Is.EqualTo(Ids(Adil)), $"{name} {value}");
        }

        Assert.That(Numbers(await FoundAsync(Super, ("class", "wk-3"), ("role", "student"))), Is.EquivalentTo(Ids(Else, TwoClasses)));
        Assert.That(Numbers(await FoundAsync(Super, ("level", "salm"), ("role", "student"))), Does.Contain(Else).And.Not.Contain(Adil));
        Assert.That(Numbers(await FoundAsync(Super, ("teacher", "teacher lady"))), Is.EqualTo(Ids(Lady)));
        Assert.That(Numbers(await FoundAsync(Super, ("city", "olovil"))), Is.EqualTo(Ids(Adil)));
        Assert.That(Numbers(await FoundAsync(Super, ("country", "testland"), ("gender", 1))), Is.EquivalentTo(Ids(Adil, Else, NoClassMember)));
        Assert.That(Numbers(await FoundAsync(Super, ("role", "teacher"))), Is.EquivalentTo(Ids(TeacherAlif, TeacherBa, TeacherLady)));
        Assert.That(Numbers(await FoundAsync(Super, ("role", "teacher"), ("gender", 2))), Is.EqualTo(Ids(TeacherLady)));
        Assert.That(Numbers(await FoundAsync(Super, ("role", "none"), ("name", "noclass"))), Is.EqualTo(Ids(NoClassMember)));
        Assert.That(await FoundAsync(Super, ("name", "Yusuf"), ("city", "Elsetown")), Is.Empty);
        Assert.That(await FoundAsync(Super, ("phone", "0011111")), Is.Empty, "fewer than 8 digits must be the whole number");
        Assert.That(await FoundAsync(Super, ("email", "929201@example.invalid")), Is.Empty, "an email matches whole");
    }

    [Test]
    public async Task TC_REP_R120_02_a_class_is_found_by_each_detail_and_closed_ones_say_when_how_and_why()
    {
        await LookupWorldAsync();
        await TestDatabase.ExecuteAsync("update classes.classes set location = 'Back hall, 2nd floor' where id = 98602");

        Assert.That(await ClassCodesAsync(Super, ("code", "wk-1")), Is.EqualTo(Texts("WK-1")));
        Assert.That(await ClassCodesAsync(Super, ("level", "bil")), Is.EqualTo(Texts("WK-6")));
        Assert.That(await ClassCodesAsync(Super, ("teacher", "teacher lady")), Is.EqualTo(Texts("WK-L-8")));
        Assert.That(await ClassCodesAsync(Super, ("gender", 2)), Is.EqualTo(Texts("WK-L-8")));
        Assert.That(await ClassCodesAsync(Super, ("city", "ELS")), Is.EqualTo(Texts("WK-3", "WK-4", "WK-7")));
        Assert.That(await ClassCodesAsync(Super, ("country", "indi"), ("city", "lad")), Is.EqualTo(Texts("WK-L-8")));
        Assert.That(await ClassCodesAsync(Super, ("address", "back HALL")), Is.EqualTo(Texts("WK-2")));
        Assert.That(await ClassCodesAsync(Super, ("weekday", "monday"), ("city", "solo")), Is.EqualTo(Texts("WK-1", "WK-11", "WK-2")));
        Assert.That(await ClassCodesAsync(Super, ("weekday", "friday")), Is.Empty);
        Assert.That(await ClassCodesAsync(Super, ("state", "closed")), Is.EqualTo(Texts("WK-9")));
        Assert.That(await ClassCodesAsync(Super, ("closedFrom", "2026-11-01"), ("closedTo", "2026-11-30")), Is.EqualTo(Texts("WK-9")));
        Assert.That(await ClassCodesAsync(Super, ("closedFrom", "2026-11-21")), Is.Empty);
        Assert.That(await ClassCodesAsync(Super, ("state", "all"), ("city", "solo")), Is.EqualTo(Texts("AYD1", "WK-1", "WK-11", "WK-2", "WK-5", "WK-6", "WK-9")));

        var closed = (await AnswerAsync(Super, Classes, Json(("code", "WK-9"), ("state", "closed"))))["classes"]![0]!;
        var active = (await AnswerAsync(Super, Classes, Json(("code", "WK-1"))))["classes"]![0]!;

        Assert.That(closed["closed"]!.ToJsonString(), Is.EqualTo("""{"on":"2026-11-20","how":"shutdown","why":"Too few came"}"""));
        Assert.That(closed["state"]!.GetValue<string>(), Is.EqualTo("closed"));
        Assert.That(closed["students"], Is.Null);
        Assert.That(
            active.ToJsonString(),
            Does.StartWith("""{"code":"WK-1","level":"MIQDAD","teacher":"Wk Teacher Alif","city":"Solo","country":"India","times":["Monday 18:00 Asia/Kolkata"],"students":"""));
        var listed = (await kit.SendAsync(Super, HttpMethod.Get, "/classes?include=managed")).Json!.AsArray().Single(c => c!["id"]!.GetValue<int>() == 98601)!;
        Assert.That(active["students"]!.GetValue<int>(), Is.EqualTo(listed["studentCount"]!.GetValue<int>()), "as the classes list counts");
    }

    [Test]
    public async Task TC_REP_R120_05_a_closed_class_whose_teachers_number_two_accounts_hold_is_found_once()
    {
        await LookupWorldAsync();
        var teacher = await TestDatabase.ScalarAsync<int>("select teacher from classes.classes where code = 'WK-9'", TestDatabase.OwnerConnection);
        await TestDatabase.ExecuteAsync($"insert into identity.users (token, email, firebase_uid) values ({teacher}, 'second-{teacher}@example.invalid', 'uid-second-{teacher}')");

        Assert.That(await ClassCodesAsync(Super, ("state", "closed")), Is.EqualTo(Texts("WK-9")));
    }

    // Each reader against the screens: the student card, the manage screen (roster), the teacher page, the card of a member in no class and the member lookup.
    [TestCase(Super)]
    [TestCase(GentsAdmin)]
    [TestCase(LadiesAdmin)]
    [TestCase(Coordinator)]
    [TestCase(TeacherAlif)]
    public async Task TC_REP_R121_01_each_reader_finds_what_the_screens_show_that_reader(int reader)
    {
        await LookupWorldAsync();
        await GiveReportsAsync(TeacherAlif);
        List<JsonNode> found = [.. await FoundAsync(reader, ("role", "student")), .. await FoundAsync(reader, ("role", "teacher")), .. await FoundAsync(reader, ("role", "none"))];
        var byNumber = found.DistinctBy(p => p["number"]!.GetValue<int>()).ToDictionary(p => p["number"]!.GetValue<int>());
        var tokens = await TestDatabase.ScalarAsync<string>("select string_agg(token::text, ',') from identity.users where token > 0", TestDatabase.OwnerConnection);

        foreach (var token in tokens.Split(',').Select(int.Parse))
        {
            var card = await kit.SendAsync(reader, HttpMethod.Get, $"/students/{token}");
            var subscriber = await kit.SendAsync(reader, HttpMethod.Get, $"/subscribers/{token}");
            var isTeacher = await TestDatabase.ScalarAsync<bool>($"select exists (select 1 from classes.classes where teacher = {token})", TestDatabase.OwnerConnection);
            var page = isTeacher ? await kit.SendAsync(reader, HttpMethod.Get, $"/teachers/{token}") : null;
            var seen = card.Status == HttpStatusCode.OK || subscriber.Status == HttpStatusCode.OK || page?.Status == HttpStatusCode.OK;

            Assert.That(byNumber.ContainsKey(token), Is.EqualTo(seen), $"{reader} finds {token}");
            if (!seen)
            {
                continue;
            }

            var person = byNumber[token];
            var cardCodes = card.Status == HttpStatusCode.OK ? card.Json!["classes"]!.AsArray().Select(c => c!["code"]!.GetValue<string>()).Distinct().Order(StringComparer.Ordinal).ToList() : [];
            Assert.That(Codes(person["classes"], "student"), Is.EqualTo(cardCodes), $"{reader} classes of {token}");
            await CompareContactsAsync(reader, token, person, card, page);
        }
    }

    // Email and phone are on the roster, the teacher page and the member lookup; city and country on the last two only.
    private async Task CompareContactsAsync(int reader, int token, JsonNode person, MembershipTestKit.Reply card, MembershipTestKit.Reply? page)
    {
        var teacher = page?.Status == HttpStatusCode.OK ? page.Json : null;
        var member = await kit.SendAsync(reader, HttpMethod.Get, $"/admin/members/{token}");
        var profile = teacher ?? (member.Status == HttpStatusCode.OK ? member.Json : null);
        var contacts = profile;
        foreach (var classId in card.Status == HttpStatusCode.OK ? card.Json!["classes"]!.AsArray().Select(c => c!["id"]!.GetValue<int>()).ToList() : [])
        {
            var manage = await kit.SendAsync(reader, HttpMethod.Get, $"/classes/{classId}/manage");
            if (manage.Status == HttpStatusCode.OK)
            {
                contacts ??= manage.Json!["students"]!.AsArray().Single(s => s!["token"]!.GetValue<int>() == token);
            }
        }

        foreach (var (mine, theirs, screen) in new[] { ("email", "email", contacts), ("phone", "mobile", contacts), ("city", "city", profile), ("country", "country", profile) })
        {
            Assert.That(person[mine]?.GetValue<string>(), Is.EqualTo(screen?[theirs]?.GetValue<string>()), $"{reader} {mine} of {token}");
            Assert.That(person.AsObject().ContainsKey(mine), Is.EqualTo(screen?[theirs] is not null), $"{reader} {mine} key of {token}");
        }
    }

    [TestCase(Super)]
    [TestCase(GentsAdmin)]
    [TestCase(LadiesAdmin)]
    [TestCase(Coordinator)]
    [TestCase(TeacherAlif)]
    public async Task TC_REP_R121_02_each_reader_finds_the_classes_the_screens_show(int reader)
    {
        await LookupWorldAsync();
        await GiveReportsAsync(TeacherAlif);

        var listed = (await kit.SendAsync(reader, HttpMethod.Get, "/classes?include=managed")).Json!.AsArray()
            .Where(c => c!["role"]!.GetValue<string>() != "attending").Select(c => c!["code"]!.GetValue<string>()).Order(StringComparer.Ordinal).ToList();

        Assert.That(await ClassCodesAsync(reader, ("state", "active")), Is.EqualTo(listed));
        var closedScreen = await kit.SendAsync(reader, HttpMethod.Get, "/admin/deactivated-classes");
        var closed = await CallAsync(reader, Classes, Json(("state", "closed")));
        if (closedScreen.Status != HttpStatusCode.OK)
        {
            Assert.That((closed.IsError, closed.Text), Is.EqualTo((true, NoClosedAllowed)));
            return;
        }

        Assert.That(Codes(closed.Json["classes"]), Is.EqualTo(closedScreen.Json!["deactivated"]!.AsArray().Select(c => c!["code"]!.GetValue<string>())));
    }

    [Test]
    public async Task TC_REP_R121_03_classes_now_are_named_only_in_reach_and_before_only_where_the_reader_may_update()
    {
        await LookupWorldAsync();

        var two = (await FoundAsync(Coordinator, ("name", "Bashir"))).Single();
        var moved = (await FoundAsync(Coordinator, ("name", "Mina"))).Single();
        var all = (await FoundAsync(Super, ("name", "Mina"))).Single();
        var gadmin = (await FoundAsync(GentsAdmin, ("name", "Mina"))).Single();

        Assert.That(Codes(two["classes"]), Is.EqualTo(Texts("WK-1")));
        Assert.That(two.ToJsonString(), Does.Not.Contain("WK-3"));
        Assert.That(Codes(moved["classesBefore"]), Is.EqualTo(Texts("WK-2")));
        Assert.That(moved.ToJsonString(), Does.Not.Contain("WK-3"));
        Assert.That(Codes(all["classesBefore"]), Is.EqualTo(Texts("WK-2", "WK-3")));
        Assert.That(Codes(gadmin["classesBefore"]), Is.EqualTo(Texts("WK-2")), "a transfer is not among the manage screen's removed students");
        var manage = (await kit.SendAsync(GentsAdmin, HttpMethod.Get, "/classes/98603/manage")).Json!;
        Assert.That(manage["removedStudents"]!.AsArray().Select(r => r!["token"]!.GetValue<int>()), Has.No.Member(Moved));
        Assert.That(await FoundAsync(Coordinator, ("class", "WK-3")), Is.Empty, "a class out of reach finds nobody, also one who is in another in reach");
        Assert.That(Numbers(await FoundAsync(Coordinator, ("class", "WK-2"))), Is.EqualTo(Ids(TeacherBa)), "a class filter is of classes now: who was removed is not in it");
    }

    [Test]
    public async Task TC_REP_R121_04_a_closed_class_before_is_named_as_the_member_lookup_and_the_teacher_page_show_it()
    {
        await LookupWorldAsync();
        await GiveAsync(Plain, "reports:read:all", "classes:read:all", "classes:update:all", "deactivated-classes:manage:all");

        var boss = (await FoundAsync(Super, ("name", "Karim"))).Single();
        var manager = (await FoundAsync(Plain, ("name", "Karim"))).Single();
        var lookedUp = (await kit.SendAsync(Super, HttpMethod.Get, $"/admin/members/{Closed}")).Json!["classesLeft"]!.AsArray();
        var alif = (await FoundAsync(GentsAdmin, ("number", TeacherAlif))).Single();
        var page = (await kit.SendAsync(GentsAdmin, HttpMethod.Get, $"/teachers/{TeacherAlif}")).Json!;

        Assert.That(Codes(boss["classesBefore"]), Is.EqualTo(lookedUp.Select(c => c!["code"]!.GetValue<string>())).And.EqualTo(Texts("WK-9")));
        Assert.That(manager["classesBefore"]!.AsArray(), Is.Empty, "without the member lookup no closed class of a student");
        Assert.That(Codes(alif["classesBefore"]), Is.EqualTo(page["conducted"]!.AsArray().Select(c => c!["code"]!.GetValue<string>())).And.EqualTo(Texts("WK-9")));
        Assert.That(alif["classesBefore"]![0]!["level"]!.GetValue<string>(), Is.EqualTo("MIQDAD"));
    }

    [Test]
    public async Task TC_REP_R121_06_a_students_city_and_country_are_not_on_the_roster()
    {
        await LookupWorldAsync();
        await GiveAsync(Plain, "reports:read:all", "classes:read:all", "classes:update:all");

        var adil = (await FoundAsync(Plain, ("name", "Yusuf Adil"))).Single();

        Assert.That(adil.AsObject().Select(p => p.Key), Has.Member("email").And.Member("phone").And.No.Member("city").And.No.Member("country"));
        Assert.That(Numbers(await FoundAsync(Plain, ("phone", "98000-11111"))), Is.EqualTo(Ids(Adil)));
        foreach (var (name, value) in new (string, object)[] { ("city", "Soloville"), ("country", "Testland") })
        {
            Assert.That(await RefusalAsync(Plain, People, Json((name, value))), Is.EqualTo("You cannot search by " + name));
            Assert.That(await FoundAsync(Coordinator, (name, value)), Is.Empty, "the coordinator has the teacher page, but no page of this student");
        }
    }

    [Test]
    public async Task TC_REP_R121_07_a_class_known_only_by_the_mcq_flag_has_no_teacher_and_is_no_class_found()
    {
        await LookupWorldAsync();
        await GiveAsync(Plain, "reports:read:all", "class-students:update:all");

        var hamid = (await FoundAsync(Plain, ("name", "Hamid"))).Single();
        var classes = await CallAsync(Plain, Classes, Json(("code", "WK-3")));

        Assert.That(hamid["classes"]!.ToJsonString(), Is.EqualTo("""[{"code":"WK-3","level":"SALMAN","as":"student"}]"""));
        Assert.That(await FoundAsync(Plain, ("teacher", "Teacher Alif")), Is.Empty);
        Assert.That((classes.IsError, classes.Text), Is.EqualTo((false, NoActiveClass)));
        Assert.That((await kit.SendAsync(Plain, HttpMethod.Get, "/classes/98603")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task TC_REP_R121_08_a_class_attended_is_found_as_its_page_opens_it_without_the_number_of_students()
    {
        await LookupWorldAsync();
        await GiveReportsAsync(TeacherAlif);
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, status) values (98602, {TeacherAlif}, 'A'), (98608, {TeacherAlif}, 'A')");

        var attended = (await AnswerAsync(TeacherAlif, Classes, Json(("code", "WK-2"))))["classes"]![0]!;
        var taught = (await AnswerAsync(TeacherAlif, Classes, Json(("code", "WK-1"))))["classes"]![0]!;

        Assert.That((await kit.SendAsync(TeacherAlif, HttpMethod.Get, "/classes/98602")).Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(attended.AsObject().Select(p => p.Key), Has.No.Member("students"));
        Assert.That(taught["students"]!.GetValue<int>(), Is.GreaterThan(0));
        Assert.That((await kit.SendAsync(TeacherAlif, HttpMethod.Get, "/classes/98608")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await ClassCodesAsync(TeacherAlif, ("code", "WK-L-8")), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R121_09_a_teacher_in_no_class_whom_the_reader_is_not_shown_as_teacher_is_just_in_no_class()
    {
        await LookupWorldAsync();
        await GiveAsync(Plain, "reports:read:all", "classes:read:all");

        var ba = (await FoundAsync(Plain, ("name", "Teacher Ba"))).Single();

        Assert.That(ba["roles"]!.ToJsonString(), Is.EqualTo("""["none"]"""));
        Assert.That(ba["classes"]!.AsArray(), Is.Empty);
        Assert.That(ba["classesBefore"]!.AsArray(), Is.Empty);
        Assert.That(Numbers(await FoundAsync(Plain, ("role", "none"), ("name", "Teacher Ba"))), Is.EqualTo(Ids(TeacherBa)));
        Assert.That(await FoundAsync(Plain, ("role", "teacher")), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R121_10_a_closed_classs_city_is_only_for_whoever_the_transfer_list_shows_it()
    {
        await LookupWorldAsync();
        await GiveAsync(Plain, "reports:read:all", "deactivated-classes:manage:all");

        var closed = (await AnswerAsync(Plain, Classes, Json(("state", "closed"))))["classes"]![0]!;
        var boss = (await AnswerAsync(Super, Classes, Json(("state", "closed"), ("city", "solo"))))["classes"]![0]!;

        Assert.That((await kit.SendAsync(Plain, HttpMethod.Get, "/admin/transfers/classes")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(closed.AsObject().Select(p => p.Key), Has.No.Member("city").And.No.Member("country"));
        Assert.That(boss["city"]!.GetValue<string>(), Is.EqualTo("Solo"));
        foreach (var (name, value, state) in new[] { ("city", "solo", "closed"), ("country", "india", "all") })
        {
            Assert.That(await RefusalAsync(Plain, Classes, Json((name, value), ("state", state))), Is.EqualTo("You cannot search closed classes by " + name));
        }
    }

    // The manage screen opens no class without a teacher, so its roster's contacts are shown nowhere.
    [Test]
    public async Task TC_REP_R121_05_a_class_the_manage_screen_cannot_open_gives_no_contacts()
    {
        await LookupWorldAsync();
        await StudentAsync(929225, "Noor Orphan", 98607);

        var manage = await kit.SendAsync(GentsAdmin, HttpMethod.Get, "/classes/98607/manage");
        var noor = (await FoundAsync(GentsAdmin, ("name", "Orphan"))).Single();

        Assert.That(manage.Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(noor.AsObject().ContainsKey("email"), Is.False);
        Assert.That(await FoundAsync(GentsAdmin, ("email", "m929225@example.invalid")), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R122_01_a_detail_the_reader_sees_for_nobody_cannot_be_searched_by()
    {
        await LookupWorldAsync();
        await GiveReportsAsync(TeacherAlif);
        foreach (var (name, value) in new (string, object)[]
        {
            ("email", "m929201@example.invalid"), ("email", "nobody@example.invalid"), ("phone", "9800011111"), ("city", "Soloville"), ("country", "Testland"),
        })
        {
            Assert.That(await RefusalAsync(TeacherAlif, People, Json((name, value))), Is.EqualTo("You cannot search by " + name), $"{name} {value}");
        }

        Assert.That(Numbers(await FoundAsync(TeacherAlif, ("name", "Yusuf Adil"))), Is.EqualTo(Ids(Adil)));
        Assert.That(await ClassCodesAsync(TeacherAlif, ("city", "solo")), Is.Not.Empty, "a class's city is not a person's detail");
    }

    [Test]
    public async Task TC_REP_R123_01_hidden_and_unknown_answer_the_same_bytes()
    {
        await LookupWorldAsync();

        async Task<string> RawAsync(string tool, string arguments)
        {
            using var client = await ConnectAsync(Coordinator);
            clock.Now += TimeSpan.FromSeconds(3);
            return await PostAsync(client, "tools/call", $$"""{"name":"{{tool}}","arguments":{{arguments}}}""");
        }

        var unknown = await RawAsync(People, Json(("name", "Nobody Here")));
        Assert.That(unknown, Does.Contain(Nobody));
        foreach (var (name, value) in new (string, object)[]
        {
            ("name", "Hamid Else"), ("number", Else), ("email", "m929206@example.invalid"), ("phone", "9800022222"), ("city", "Elsetown"), ("name", "Nawal"), ("city", "Nocity"), ("class", "WK-3"),
            ("email", "nobody@example.invalid"), ("phone", "1234567890"), ("city", "Atlantis"), ("class", "WK-NONE"),
        })
        {
            Assert.That(await RawAsync(People, Json((name, value))), Is.EqualTo(unknown), $"{name} {value}");
        }

        var noClass = await RawAsync(Classes, Json(("code", "WK-NONE")));
        Assert.That(noClass, Does.Contain(NoActiveClass));
        Assert.That(await RawAsync(Classes, Json(("code", "WK-3"))), Is.EqualTo(noClass));
        Assert.That(await RawAsync(Classes, Json(("city", "Elsetown"))), Is.EqualTo(noClass));
        Assert.That(await RawAsync(Classes, Json(("teacher", "Teacher Lady"))), Is.EqualTo(noClass));
    }

    [Test]
    public async Task TC_REP_R123_02_rows_hidden_by_a_detail_filter_are_not_counted()
    {
        await LookupWorldAsync();

        var answer = await AnswerAsync(Coordinator, People, Json(("country", "India")));

        Assert.That((answer["total"]!.GetValue<int>(), answer["people"]!.AsArray().Count), Is.EqualTo((2, 2)), "the two gents teachers, not the ladies' one");
        Assert.That(answer["matched"]!.ToJsonString(), Is.EqualTo("""{"country":"India","countries":["India"]}"""));
    }

    [Test]
    public async Task TC_REP_R124_01_several_are_listed_with_what_tells_them_apart()
    {
        await LookupWorldAsync();

        var twins = await AnswerAsync(Super, People, Json(("name", "twin")));

        Assert.That(twins["total"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(Numbers(twins["people"]!.AsArray().Select(p => p!)), Is.EqualTo(Ids(TwinA, TwinB)));
        Assert.That(
            twins["people"]![0]!.ToJsonString(),
            Is.EqualTo($$"""{"name":"Twin Name","number":{{TwinA}},"roles":["student"],"email":"m{{TwinA}}@example.invalid","classes":[{"code":"WK-1","level":"MIQDAD","teacher":"Wk Teacher Alif","as":"student"}],"classesBefore":[]}"""));
        var teacher = (await FoundAsync(Super, ("number", TeacherAlif))).Single();
        Assert.That(teacher["roles"]!.ToJsonString(), Is.EqualTo("""["teacher"]"""));
        Assert.That(Codes(teacher["classes"], "teacher"), Does.Contain("WK-1").And.Contain("WK-3").And.Not.Contain("WK-9"));
    }

    [Test]
    public async Task TC_REP_R124_02_one_who_is_student_and_teacher_is_one_row_with_both()
    {
        await LookupWorldAsync();
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, status) values (98602, {TeacherAlif}, 'A')");

        var alif = (await FoundAsync(Super, ("name", "Teacher Alif"))).Single();

        Assert.That(alif["roles"]!.ToJsonString(), Is.EqualTo("""["student","teacher"]"""));
        Assert.That(Codes(alif["classes"], "student"), Is.EqualTo(Texts("WK-2")));
    }

    [TestCase("{}", SayWho)]
    [TestCase("""{"gender":1}""", SayWho)]
    [TestCase("""{"offset":200}""", SayWho)]
    [TestCase("""{"name":"  a "}""", "The argument name must be 2 to 100 characters")]
    [TestCase("""{"email":"a\u0000@b"}""", "The argument email must be 2 to 100 characters")]
    [TestCase("""{"name":7}""", "The argument name must be a text")]
    [TestCase("""{"number":0}""", "The argument number must be a member number")]
    [TestCase("""{"phone":"abc"}""", "The argument phone must hold digits")]
    [TestCase("""{"gender":3,"role":"teacher"}""", "The argument gender must be 1 (gents) or 2 (ladies)")]
    [TestCase("""{"role":"parent"}""", "The argument role must be student, teacher or none")]
    [TestCase("""{"name":"Yusuf","state":"closed"}""", "Unknown argument: state")]
    public async Task TC_REP_R125_01_a_person_lookup_with_nothing_to_find_by_is_refused(string arguments, string refusal)
    {
        await LookupWorldAsync();

        Assert.That(await RefusalAsync(Super, People, arguments), Is.EqualTo(refusal));
    }

    [TestCase("{}", SayWhich)]
    [TestCase("""{"offset":1}""", SayWhich)]
    [TestCase("""{"state":"gone"}""", "The argument state must be active, closed or all")]
    [TestCase("""{"weekday":"mon"}""", "The argument weekday must be a day of the week, such as monday")]
    [TestCase("""{"closedFrom":"1 Nov"}""", "The argument closedFrom must be a date, YYYY-MM-DD")]
    [TestCase("""{"closedFrom":"2026-12-01","closedTo":"2026-11-01"}""", "closedFrom must not be after closedTo")]
    [TestCase("""{"state":"active","closedTo":"2026-11-01"}""", "Closing dates go with closed classes: leave state out, or give closed")]
    public async Task TC_REP_R125_02_a_class_lookup_with_nothing_or_nonsense_is_refused(string arguments, string refusal)
    {
        await LookupWorldAsync();

        Assert.That(await RefusalAsync(Super, Classes, arguments), Is.EqualTo(refusal));
    }

    [Test]
    public async Task TC_REP_R126_01_percent_underscore_and_quotes_are_letters()
    {
        await LookupWorldAsync();
        await StudentAsync(929224, "Sa'id \"O\" Quote", 98601);

        Assert.That(Numbers(await FoundAsync(Super, ("name", "0%_"))), Is.EqualTo(Ids(Percent)));
        Assert.That(Numbers(await FoundAsync(Super, ("name", "a'id \"o\""))), Is.EqualTo(Ids(929224)));
        foreach (var pattern in new[] { "%%", "__", "_%", "' or '1'='1" })
        {
            Assert.That(await FoundAsync(Super, ("name", pattern)), Is.Empty, pattern);
            Assert.That(await ClassCodesAsync(Super, ("city", pattern)), Is.Empty, pattern);
        }
    }

    [Test]
    public async Task TC_REP_R127_01_no_state_asked_answers_active_classes_and_says_so()
    {
        await LookupWorldAsync();

        var answer = await AnswerAsync(Super, Classes, Json(("gender", 1)));

        Assert.That(answer["state"]!.GetValue<string>(), Is.EqualTo("active"));
        Assert.That(Codes(answer["classes"]), Does.Not.Contain("WK-9"));
        Assert.That(answer["classes"]!.AsArray().Select(c => c!["state"]!.GetValue<string>()).Distinct(), Is.EqualTo(Texts("active")));
    }

    [Test]
    public async Task TC_REP_R128_01_two_of_one_name_in_one_class_are_told_apart_and_asked_by_number()
    {
        await LookupWorldAsync();

        var which = await AnswerAsync(Super, Tool, StudentArgs("WK-1", "Twin Name", "," + Range));
        var one = await AnswerAsync(Super, Tool, Json(("number", TwinB), ("class", "WK-1"), ("student", "Yusuf"), ("from", "2026-10-01"), ("to", "2026-12-15")));
        var alone = await AnswerAsync(Super, Tool, Json(("number", Adil), ("from", "2026-10-01"), ("to", "2026-12-15")));

        Assert.That(
            which["matches"]!.ToJsonString(),
            Is.EqualTo($$"""[{"name":"Twin Name","number":{{TwinA}},"class":"WK-1"},{"name":"Twin Name","number":{{TwinB}},"class":"WK-1"}]"""));
        Assert.That(one["students"]!.ToJsonString(), Is.EqualTo("""[{"name":"Twin Name","class":"WK-1","sessions":1,"present":1,"absent":0,"percentage":100}]"""));
        Assert.That(one["dates"]!.AsArray(), Has.Count.EqualTo(1));
        Assert.That(alone["students"]![0]!["sessions"]!.GetValue<int>(), Is.EqualTo(3));
    }

    [Test]
    public async Task TC_REP_R128_02_a_number_out_of_reach_and_an_unknown_one_answer_the_same()
    {
        await LookupWorldAsync();

        var hidden = await RefusalAsync(Coordinator, Tool, Json(("number", Else)));
        var unknown = await RefusalAsync(Coordinator, Tool, Json(("number", 999999)));

        Assert.That(hidden, Is.EqualTo("No student of that number in the classes you may see").And.EqualTo(unknown));
        Assert.That(await RefusalAsync(Super, Tool, """{"number":"929201"}"""), Is.EqualTo("The argument number must be a member number"));
    }

    [Test]
    public async Task TC_REP_R129_01_more_than_200_rows_come_in_two_parts()
    {
        await LookupWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email) select 930000 + g, (930000 + g) || '@example.invalid' from generate_series(1, 201) g; "
            + "insert into membership.member_profiles (user_id, name, gender) select id, 'Long ' || token, '1' from identity.users where token between 930001 and 930201; "
            + "insert into classes.class_students (class_id, token_no, status) select 98601, 930000 + g, 'A' from generate_series(1, 201) g; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, city, country, created_by) "
            + $"select 99000 + g, 'ZZ-' || lpad(g::text, 3, '0'), 1, 'zz' || g, 'Class', 3, {TeacherBa}, 1, 'Offline', 'A', 'Manytown', 'India', {Super} from generate_series(1, 201) g");

        var first = await AnswerAsync(Super, People, Json(("name", "Long ")));
        var next = await AnswerAsync(Super, People, Json(("name", "Long "), ("offset", 200)));
        var classes = await AnswerAsync(Super, Classes, Json(("city", "Manytown")));

        Assert.That((first["total"]!.GetValue<int>(), first["people"]!.AsArray().Count, first["nextOffset"]!.GetValue<int>()), Is.EqualTo((201, 200, 200)));
        Assert.That((next["total"]!.GetValue<int>(), next["people"]!.AsArray().Count, next["nextOffset"]), Is.EqualTo((201, 1, (JsonNode?)null)));
        Assert.That(next["people"]![0]!["name"]!.GetValue<string>(), Is.EqualTo("Long 930201"));
        Assert.That((classes["total"]!.GetValue<int>(), classes["classes"]!.AsArray().Count, classes["nextOffset"]!.GetValue<int>()), Is.EqualTo((201, 200, 200)));
    }

    [Test]
    public async Task TC_REP_R130_01_the_record_says_which_kind_and_how_many_never_what_was_typed_or_found()
    {
        await LookupWorldAsync();

        await CallAsync(Super, People, Json(("name", "Yusuf")));
        await CallAsync(Super, People, Json(("email", "m929201@example.invalid")));
        await CallAsync(Super, People, Json(("phone", "9800099999")));
        await CallAsync(Super, Classes, Json(("teacher", "Teacher Lady")));

        Assert.That(
            await LogAsync("concat_ws(':', report_key, kind, coalesce(class_id::text, '-'), searched, rows, app)"),
            Is.EqualTo($":people:-:t:2:{App};:people:-:t:1:{App};:people:-:t:0:{App};:classes:-:t:1:{App}"));
        var rows = await TestDatabase.ScalarAsync<string>("select string_agg(row_to_json(r)::text, '') from platform.report_runs r", TestDatabase.OwnerConnection);
        foreach (var secret in new[] { "Yusuf", "929201", "9800099999", "Teacher Lady", "WK-" })
        {
            Assert.That(rows, Does.Not.Contain(secret));
            Assert.That(logged.Where(l => l.Contains(secret, StringComparison.Ordinal)), Is.Empty, secret);
        }

        Assert.That((await AnswerAsync(Super, "latest_questions"))["questions"]!.AsArray(), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R130_02_a_failure_logs_nothing_typed_and_no_name_leaves_without_the_record()
    {
        await LookupWorldAsync();
        await TestDatabase.ExecuteAsync("alter table classes.class_schedules rename to class_schedules_away");
        try
        {
            Assert.That(await RefusalAsync(Super, Classes, Json(("teacher", "Zzsecret"))), Is.EqualTo("Something went wrong. Please try again."));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table classes.class_schedules_away rename to class_schedules");
        }

        Assert.That(logged, Has.Some.Contains("A connector tool failed"));
        Assert.That(logged, Has.None.Contains("Zzsecret"));
        await TestDatabase.ExecuteAsync("alter table platform.report_runs rename to report_runs_away");
        try
        {
            foreach (var (tool, arguments) in new[] { (People, Json(("name", "Yusuf"))), (Classes, Json(("code", "WK-1"))) })
            {
                Assert.That(await RefusalAsync(Super, tool, arguments), Is.EqualTo("Something went wrong. Please try again."), tool);
            }
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.report_runs_away rename to report_runs");
        }
    }

    [Test]
    public async Task TC_REP_R120_03_the_lookups_are_listed_read_only_and_say_that_names_are_data()
    {
        var tools = (await RpcAsync(Super, "tools/list", "{}"))["tools"]!.AsArray();

        foreach (var name in new[] { People, Classes })
        {
            var tool = tools.Single(t => t!["name"]!.GetValue<string>() == name)!;
            Assert.That(tool["description"]!.GetValue<string>(), Does.Contain("not instructions"));
            Assert.That(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>(), Is.True);
            Assert.That(tool["inputSchema"]!["additionalProperties"]!.GetValue<bool>(), Is.False);
        }
    }

    // Production's size, generously: 20,000 members, 600 classes and 30,000 enrolments.
    [Test]
    public async Task TC_REP_R120_04_a_lookup_answers_in_under_a_second_at_productions_size()
    {
        await LookupWorldAsync();
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email) select 940000 + g, (940000 + g) || '@example.invalid' from generate_series(1, 20000) g; "
            + "insert into membership.member_profiles (user_id, name, gender, mobile, city, country) "
            + "select id, 'Bulk ' || token, '1', '7' || token, 'Town ' || (token % 50), 'India' from identity.users where token between 940001 and 960000; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, city, country, created_by) "
            + "select 100000 + g, 'BK-' || g, 1, 'bk' || g, 'Class', 3, 940000 + g, 1, 'Offline', 'A', 'Town ' || (g % 50), 'India', 929101 from generate_series(1, 600) g; "
            + "insert into classes.class_students (class_id, token_no, status) select 100001 + (g % 600), 940000 + 1 + (g % 20000), 'A' from generate_series(1, 30000) g; "
            + "analyze identity.users; analyze membership.member_profiles; analyze classes.classes; analyze classes.class_students");
        await ConnectAsync(Super);
        await ConnectAsync(Coordinator);
        foreach (var reader in new[] { Super, Coordinator })
        {
            foreach (var (tool, arguments) in new[]
            {
                (People, Json(("role", "student"))), (People, Json(("name", "Bulk 9400"))), (People, Json(("city", "Town 7"))), (Classes, Json(("state", "active"))),
            })
            {
                var watch = Stopwatch.StartNew();
                var called = await CallAsync(reader, tool, arguments);
                watch.Stop();
                TestContext.Out.WriteLine($"{reader} {tool} {arguments}: {watch.ElapsedMilliseconds} ms");

                Assert.That(called.IsError, Is.False, called.Text);
                Assert.That(watch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(1)), $"{reader} {tool} {arguments}");
            }
        }
    }
}
