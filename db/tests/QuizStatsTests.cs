using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The quiz competition's participation statistics by city (GET /admin/quiz/stats and /admin/quiz/stats/members; PHP web/score/stats.php), against a real database through the API as the limited role.
/// World: 925001 holds quiz:admin, 925002 holds nothing. Members 925101 to 925105 (names Alpha to Echo), a two-episode quiz, 925102 is a student of an active class and 925105 of a closed one.
/// Scoreboard: 925101 Mumbai, India (full marks twice), 925102 Kalyan, India (full marks, then none), 925103 Pune, India (5 of 10 in episode 2), 925104 Pune (a city with no country, never took part),
/// 925105 "mumbai, india" (4 of 10). Winners: 925101 twice (episode 1 prize 1, episode 2 prize 1), 925103 (episode 1 prize 2) and the Mega winner 925105.
/// </summary>
[TestFixture]
public sealed class QuizStatsTests
{
    private const int Admin = 925001;
    private const int Nobody = 925002;
    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task StartAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.user_permissions, assessment.quiz_state, classes.class_students, classes.classes restart identity cascade; "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into platform.languages (id, name) values (9251, 'Testish') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing");
        kit = new MembershipTestKit();
        await MembershipTestKit.AddMemberAsync(Admin, "Stats Admin", "1");
        await MembershipTestKit.AddMemberAsync(Nobody, "Stats Nobody", "1");
        await TestDatabase.ExecuteAsync(
            "insert into access.user_permissions (user_id, permission, revoked_at) select id, 'quiz:admin:all', null from identity.users where token = " + Admin);
        var names = L("Alpha", "Bravo", "Charlie", "Delta", "Echo");
        for (var i = 0; i < names.Length; i++)
        {
            var token = 925101 + i;
            await MembershipTestKit.AddMemberAsync(token, names[i] + " Member", i == 0 ? "1" : "2");
        }

        await TestDatabase.ExecuteAsync(
            "update membership.member_profiles set mobile = '+910000925' || (select token from identity.users u where u.id = user_id), zip = '4000' || (select token % 10 from identity.users u where u.id = user_id), "
            + "city = 'Somewhere', country = 'India', age_range = '3', language = 9251 where user_id in (select id from identity.users where token between 925101 and 925105); "
            + "update membership.member_profiles set age_range = 'junk', language = 0, gender = 'Male' where user_id = (select id from identity.users where token = 925103); "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, city) values "
            + "(92501, 'ST-1', 1, 'stlnk1', 'St One', 3, 925001, 1, 'Offline', 'A', 925001, 'Stville'), (92502, 'ST-2', 1, 'stlnk2', 'St Closed', 3, 925001, 1, 'Offline', 'I', 925001, 'Stville'); "
            + "insert into classes.class_students (class_id, token_no, joined_on, mcq_admin, status, removed_at) values (92501, 925102, current_date, 0, 'A', null), (92502, 925105, current_date, 0, 'A', null)");
        await Put("quiz_day", "2");
        await Put("timestamps", """{"scoreboard_downloaded_at": "2026-12-02 12:00:00"}""");
        await Put("scoreboard",
            """
            [[1, 925101, "Alpha Member", "Mumbai, India", "10 / 10", "10 / 10"],
             [2, 925102, "Bravo Member", "Kalyan, India", "10 / 10", ""],
             [3, 925103, "Charlie Member", "Pune, India", "", "5 / 10"],
             [4, 925104, "Delta Member", "Pune", "", ""],
             [5, 925105, "Echo Member", "mumbai, india", "4 / 10", ""]]
            """);
        await Put("participants",
            """{"1": [{"token": 925101, "score": "10 / 10"}, {"token": 925102, "score": "10 / 10"}, {"token": 925105, "score": "4 / 10"}, {"token": 925101, "score": "9 / 10"}], "2": [{"token": 925101, "score": "10 / 10"}, {"token": 925103, "score": "5 / 10"}]}""");
        await Put("winners",
            """
            {"1": [{"episode": 1, "prize": 1, "token": 925101}, {"episode": 1, "prize": 2, "token": 925103}],
             "2": [{"episode": 2, "prize": 1, "token": 925101}],
             "mega": {"episode": "MEGA", "prize": "MEGA", "token": 925105}}
            """);
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    private static Task Put(string name, string document) => TestDatabase.ExecuteAsync(
        $"insert into assessment.quiz_state (name, document) values ('{name}', '{document.Replace("'", "''", StringComparison.Ordinal)}'::jsonb) on conflict (name) do update set document = excluded.document");

    private static string[] L(params string[] items) => items;

    private Task<MembershipTestKit.Reply> Get(int caller, string path) => kit.SendAsync(caller, HttpMethod.Get, path);

    private static string[] Cities(JsonNode? body) => body!["cities"]!.AsArray().Select(c => c!["city"]!.GetValue<string>()).ToArray();

    private static string[] Names(JsonNode? body) => body!["items"]!.AsArray().Select(c => c!["name"]!.GetValue<string>()).ToArray();

    [Test]
    public async Task A_quiz_admin_gets_the_figures_by_city_with_two_spellings_grouped()
    {
        var reply = await Get(Admin, "/admin/quiz/stats");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(Cities(reply.Json), Is.EqualTo(L("Mumbai, India", "Pune, India", string.Empty)));
        var mumbai = reply.Json!["cities"]![0]!;
        Assert.That(mumbai["total"]!.GetValue<int>(), Is.EqualTo(3), "Mumbai, Kalyan and a lower case spelling are one city");
        Assert.That(mumbai["by_episode"]!.ToJsonString(), Is.EqualTo("""{"1":3,"2":1}"""));
        Assert.That(reply.Json["totals"]!["participants"]!.ToJsonString(), Is.EqualTo("""{"total":4,"by_episode":{"1":4,"2":2}}"""));
        Assert.That(reply.Json["totals"]!["winners"]!.ToJsonString(), Is.EqualTo("""{"total":4,"by_episode":{"1":2,"2":1}}"""));
        Assert.That(reply.Json["stats_as_of"]!.GetValue<string>(), Is.EqualTo("2026-12-02T12:00:00"));
        Assert.That(reply.Json["quiz_day"]!.GetValue<int>(), Is.EqualTo(2));
    }

    [Test]
    public async Task Only_winners_keeps_the_members_with_a_full_score()
    {
        var reply = await Get(Admin, "/admin/quiz/stats?only_winners=1");

        Assert.That(Cities(reply.Json), Is.EqualTo(L("Mumbai, India")));
        Assert.That(reply.Json!["cities"]![0]!["total"]!.GetValue<int>(), Is.EqualTo(2));
    }

    [Test]
    public async Task Only_students_keeps_members_of_an_active_class_and_max_limits_the_rows_only()
    {
        var students = await Get(Admin, "/admin/quiz/stats?only_students=1");
        var limited = await Get(Admin, "/admin/quiz/stats?max=1");
        var zero = await Get(Admin, "/admin/quiz/stats?max=0");

        Assert.That(Cities(students.Json), Is.EqualTo(L("Mumbai, India")));
        Assert.That(students.Json!["cities"]![0]!["total"]!.GetValue<int>(), Is.EqualTo(1), "925105 is in a closed class");
        Assert.That(Cities(limited.Json), Is.EqualTo(L("Mumbai, India")));
        Assert.That(limited.Json!["city_count"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(limited.Json["totals"]!["valid"]!["total"]!.GetValue<int>(), Is.EqualTo(4), "totals count every city");
        Assert.That(Cities(zero.Json), Has.Length.EqualTo(3), "a max below 1 means 30");
    }

    [Test]
    public async Task A_member_without_quiz_admin_is_refused_and_a_stranger_is_not_signed_in()
    {
        Assert.That((await Get(Nobody, "/admin/quiz/stats")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await Get(Nobody, "/admin/quiz/stats/members?city=winners")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, "/admin/quiz/stats")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task The_members_of_a_city_carry_what_the_page_shows_in_name_order()
    {
        var reply = await Get(Admin, "/admin/quiz/stats/members?city=" + Uri.EscapeDataString("Mumbai, India"));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(Names(reply.Json), Is.EqualTo(L("Alpha Member", "Bravo Member", "Echo Member")));
        var alpha = reply.Json!["items"]![0]!.AsObject();
        Assert.That(alpha.Select(p => p.Key), Is.EqualTo(L("token", "name", "email", "mobile", "language", "gender", "age_range", "zip", "city", "country", "class")));
        Assert.That(alpha["token"]!.GetValue<int>(), Is.EqualTo(925101));
        Assert.That(alpha["email"]!.GetValue<string>(), Is.EqualTo("m925101@example.invalid"));
        Assert.That(alpha["language"]!.GetValue<string>(), Is.EqualTo("Testish"));
        Assert.That(alpha["gender"]!.GetValue<string>(), Is.EqualTo("Male"));
        Assert.That(alpha["age_range"]!.GetValue<string>(), Is.EqualTo("26 to 40"));
        Assert.That(alpha["city"]!.GetValue<string>(), Is.EqualTo("Somewhere"), "the member's own profile city, not the scoreboard's");
        Assert.That(alpha["class"], Is.Null);
        Assert.That(reply.Json["items"]![1]!["class"]!.GetValue<string>(), Is.EqualTo("ST-1"));
        Assert.That(reply.Json["total"]!.GetValue<int>(), Is.EqualTo(3));
    }

    [Test]
    public async Task Unknown_values_of_gender_language_and_age_range_read_not_specified()
    {
        var reply = await Get(Admin, "/admin/quiz/stats/members?city=" + Uri.EscapeDataString("Pune, India"));

        var charlie = reply.Json!["items"]![0]!;
        Assert.That(charlie["language"]!.GetValue<string>(), Is.EqualTo("Not specified"));
        Assert.That(charlie["gender"]!.GetValue<string>(), Is.EqualTo("Not specified"), "a gender that is text, not an id");
        Assert.That(charlie["age_range"]!.GetValue<string>(), Is.EqualTo("Not specified"));
    }

    [Test]
    public async Task The_city_list_takes_the_same_filters_and_is_paged()
    {
        var city = Uri.EscapeDataString("Mumbai, India");
        var students = await Get(Admin, "/admin/quiz/stats/members?only_students=1&city=" + city);
        var winners = await Get(Admin, "/admin/quiz/stats/members?only_winners=1&city=" + city);
        var paged = await Get(Admin, "/admin/quiz/stats/members?pageSize=2&page=2&city=" + city);

        Assert.That(Names(students.Json), Is.EqualTo(L("Bravo Member")));
        Assert.That(Names(winners.Json), Is.EqualTo(L("Alpha Member", "Bravo Member")));
        Assert.That(Names(paged.Json), Is.EqualTo(L("Echo Member")));
        Assert.That(paged.Json!["total"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(paged.Json["hasNext"]!.GetValue<bool>(), Is.False);
    }

    [Test]
    public async Task The_winners_list_shows_the_last_prize_of_each_winner_sorted_by_episode_then_prize()
    {
        var reply = await Get(Admin, "/admin/quiz/stats/members?city=winners");

        Assert.That(Names(reply.Json), Is.EqualTo(L("Charlie Member", "Alpha Member", "Echo Member")));
        var items = reply.Json!["items"]!.AsArray();
        Assert.That(items.Select(i => i!["episode"]!.GetValue<string>()), Is.EqualTo(L("1", "2", "MEGA")));
        Assert.That(items.Select(i => i!["prize"]!.GetValue<string>()), Is.EqualTo(L("2", "1", "MEGA")));
        var students = await Get(Admin, "/admin/quiz/stats/members?city=winners&only_students=1");
        Assert.That(students.Json!["items"]!.AsArray(), Is.Empty, "no winner is in an active class");
    }

    [Test]
    public async Task An_unknown_city_has_no_members_and_a_missing_city_is_refused()
    {
        var unknown = await Get(Admin, "/admin/quiz/stats/members?city=Nowhere");
        var missing = await Get(Admin, "/admin/quiz/stats/members");

        Assert.That(unknown.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(unknown.Json!["items"]!.AsArray(), Is.Empty);
        Assert.That(unknown.Json["total"]!.GetValue<int>(), Is.Zero);
        Assert.That(missing.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
    }

    [Test]
    public async Task Before_any_download_the_figures_are_empty()
    {
        await TestDatabase.ExecuteAsync("truncate assessment.quiz_state");

        var reply = await Get(Admin, "/admin/quiz/stats");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(reply.Json!["cities"]!.AsArray(), Is.Empty);
        Assert.That(reply.Json["stats_as_of"], Is.Null);
    }

    [Test]
    public async Task The_members_view_publishes_the_age_range_and_language_at_its_end()
    {
        var columns = await TestDatabase.ScalarAsync<string>(
            "select string_agg(column_name, ',' order by ordinal_position) from information_schema.columns where table_schema = 'membership' and table_name = 'v_members'",
            TestDatabase.OwnerConnection);

        Assert.That(columns, Is.EqualTo("token,user_id,name,mobile,gender,city,state,country,zip,age_range,language"));
    }
}
