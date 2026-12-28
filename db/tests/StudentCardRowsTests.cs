using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// <c>rows</c> on a class of GET /students/{token} (issue 542, FIG-R20, R22): <c>own</c> or <c>report</c> says which rows route opens that student, and that route is called here to prove it answers.
/// </summary>
public sealed class StudentCardRowsTests
{
    private const int Super = 901621;
    private const int Teacher = 901622;
    private const int Coordinator = 901623;
    private const int GentsAdmin = 901624;
    private const int Reader = 901625;
    private const int Flagged = 901626;
    private const int TeachingCoordinator = 901627;
    private const int Gent = 901631;
    private const int Lady = 901632;

    private const int Gents = 9971;
    private const int Ladies = 9972;
    private const int Demo = 9973;
    private const int NoGender = 9974;
    private const int LeadTaught = 9975;
    private const int NoLevel = 9976;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate classes.class_attendance, classes.class_sessions, classes.class_students, classes.classes, access.user_permissions, access.class_access_rules restart identity cascade");
        var users = new Dictionary<int, int>();
        foreach (var token in new[] { Super, Teacher, Coordinator, GentsAdmin, Reader, Flagged, TeachingCoordinator, Gent, Lady })
        {
            users[token] = await MembershipTestKit.AddMemberAsync(token, "Rows " + token, token == Lady ? "2" : "1");
        }

        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({users[Super]}, 1), ({users[Coordinator]}, 5), ({users[GentsAdmin]}, 3), ({users[TeachingCoordinator]}, 5); "
            + $"insert into access.user_permissions (user_id, permission) values ({users[Reader]}, 'classes:read:all'), "
            + $"({users[GentsAdmin]}, 'classes:read:assigned'), ({users[GentsAdmin]}, 'reports:read:assigned'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'card'), (2, {GentsAdmin}, 2, 'card'), (3, {TeachingCoordinator}, 1, 'card'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, level_id) values (1, 'level', false, 3), (2, 'level', false, 4), (3, 'level', false, 3); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3), (4, 'AM', 'AMMAR', 4) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + Class(Gents, "ROWS-G", 3, Teacher, "1") + ", "
            + Class(Ladies, "ROWS-L", 4, Super + 100, "2") + ", "
            + Class(Demo, "AYD1", 3, Super + 100, "1") + ", "
            + Class(NoGender, "ROWS-N", 3, Super + 100, "null") + ", "
            + Class(LeadTaught, "ROWS-T", 4, TeachingCoordinator, "1") + ", "
            + Class(NoLevel, "ROWS-X", null, Teacher, "1"));
        await AttendedAsync(Gents, Gent);
        await AttendedAsync(Demo, Gent);
        await AttendedAsync(NoGender, Gent);
        await AttendedAsync(LeadTaught, Gent);
        await AttendedAsync(NoLevel, Gent);
        await AttendedAsync(Ladies, Lady);
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, joined_on, mcq_admin) values ({Gents}, {Flagged}, current_date - 20, 1)");
    }

    private static string Class(int id, string code, int? level, int teacher, string gender) =>
        string.Create(CultureInfo.InvariantCulture, $"({id}, '{code}', 1, 'rows{id}', 'Rows Class', {level?.ToString(CultureInfo.InvariantCulture) ?? "null"}, {teacher}, {gender}, 'Offline', 'A', {Super})");

    private static Task AttendedAsync(int classId, int token) =>
        TestDatabase.ExecuteAsync(
            $"insert into classes.class_students (class_id, token_no, joined_on) values ({classId}, {token}, current_date - 20); "
            + "with s as (insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) "
            + $"values ({classId}, {Super}, current_date - 2, 1, {Super}) returning id) "
            + $"insert into classes.class_attendance (session_id, token, present) select s.id, {token}, 1 from s");

    private async Task<Dictionary<string, JsonObject>> ClassesAsync(int caller, int student)
    {
        var card = await kit.SendAsync(caller, HttpMethod.Get, $"/students/{student}");
        Assert.That(card.Status, Is.EqualTo(HttpStatusCode.OK), card.Body);
        return card.Json!["classes"]!.AsArray().ToDictionary(c => c!["code"]!.GetValue<string>(), c => c!.AsObject());
    }

    /// <summary>The route the card's class names, asked as the app asks it.</summary>
    private Task<MembershipTestKit.Reply> RowsAsync(int caller, int student, JsonObject item)
    {
        var classId = item["id"]!.GetValue<int>();
        var path = item["rows"]!.GetValue<string>() == "own"
            ? $"/reports/student-matrix/{student}/rows?class_id={classId}&students=own"
            : $"/reports/students/{student}/rows?class_id={classId}&gender={item["gender"]!.GetValue<int>()}";
        return kit.SendAsync(caller, HttpMethod.Get, path);
    }

    [TestCase(Teacher, Gent, "ROWS-G", "own", null)]
    [TestCase(TeachingCoordinator, Gent, "ROWS-T", "own", null)]
    [TestCase(TeachingCoordinator, Gent, "ROWS-G", "report", 1)]
    [TestCase(Coordinator, Gent, "ROWS-G", "report", 1)]
    [TestCase(Super, Gent, "ROWS-G", "report", 1)]
    [TestCase(Super, Lady, "ROWS-L", "report", 2)]
    public async Task TC_FIG_R20_01_The_card_names_the_rows_route_that_answers_the_caller_for_that_class(int caller, int student, string code, string rows, int? gender)
    {
        var item = (await ClassesAsync(caller, student))[code];

        Assert.That((item["rows"]?.GetValue<string>(), item["gender"]?.GetValue<int>()), Is.EqualTo((rows, gender)));
        Assert.That(item.ContainsKey("gender"), Is.EqualTo(gender is not null));
        var answer = await RowsAsync(caller, student, item);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
    }

    [TestCase(Reader, Gent, "ROWS-G")]
    [TestCase(GentsAdmin, Lady, "ROWS-L")]
    [TestCase(Super, Gent, "AYD1")]
    [TestCase(Super, Gent, "ROWS-N")]
    [TestCase(Super, Gent, "ROWS-X")]
    [TestCase(Teacher, Gent, "ROWS-X")]
    public async Task TC_FIG_R22_01_A_class_no_rows_route_would_open_has_neither_key(int caller, int student, string code)
    {
        var item = (await ClassesAsync(caller, student))[code];

        Assert.That(item.Select(p => p.Key), Is.EqualTo((string[])["id", "code", "level"]));
    }

    [Test]
    public async Task TC_FIG_R22_01_An_MCQ_admin_gets_no_card_to_open_anything_from()
    {
        var card = await kit.SendAsync(Flagged, HttpMethod.Get, $"/students/{Gent}");

        Assert.That(card.Status, Is.EqualTo(HttpStatusCode.NotFound), card.Body);
    }
}
