using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The year of birth on GET /students/{token} (issue 410, capability extra-student-birth-year): the class's teacher, its coordinators and administrators get the key; nobody else does.
/// </summary>
public sealed class StudentCardBirthYearTests
{
    private const int Admin = 901601;
    private const int Teacher = 901602;
    private const int OtherTeacher = 901603;
    private const int Coordinator = 901604;
    private const int Reader = 901605;
    private const int Classmate = 901611;
    private const int Flagged = 901612;
    private const int Student = 901613;

    private const int Taught = 9961;
    private const int Other = 9962;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate classes.class_students, classes.classes, access.user_permissions, access.class_access_rules restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Card Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Card Teacher", "1");
        await MembershipTestKit.AddMemberAsync(OtherTeacher, "Card Other Teacher", "1");
        var coordinator = await MembershipTestKit.AddMemberAsync(Coordinator, "Card Coordinator", "1");
        var reader = await MembershipTestKit.AddMemberAsync(Reader, "Card Reader", "1");
        await MembershipTestKit.AddMemberAsync(Classmate, "Card Classmate", "1");
        await MembershipTestKit.AddMemberAsync(Flagged, "Card Flagged", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Card Student", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1), ({coordinator}, 5); "
            + $"insert into access.user_permissions (user_id, permission) values ({reader}, 'classes:read:all'); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'card level 3'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, level_id) values (1, 'level', false, 3); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3), (4, 'AM', 'AMMAR', 4) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({Taught}, 'CARD-1', 1, 'cardlink1', 'Card Class', 3, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({Other}, 'CARD-2', 1, 'cardlink2', 'Other Card Class', 4, {OtherTeacher}, 1, 'Offline', 'A', {Admin}); "
            + $"insert into classes.class_students (class_id, token_no, joined_on, mcq_admin) values ({Taught}, {Student}, current_date, 0), ({Taught}, {Classmate}, current_date, 0), ({Taught}, {Flagged}, current_date, 1)");
    }

    private Task<MembershipTestKit.Reply> CardAsync(int caller, int token = Student) => kit.SendAsync(caller, HttpMethod.Get, $"/students/{token}");

    private static Task ProfileYearAsync(int year) =>
        TestDatabase.ExecuteAsync($"update membership.member_profiles set birth_year = {year} where user_id in (select id from identity.users where token = {Student})");

    private static Task RegistrationAsync(int year, string createdAt) =>
        TestDatabase.ExecuteAsync($"insert into membership.class_registrations (token, birth_year, status, created_at) values ({Student}, {year}, 'Accepted', '{createdAt}')");

    private static int? YearOf(MembershipTestKit.Reply reply)
    {
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var card = reply.Json!.AsObject();
        Assert.That(card.ContainsKey("birthYear"), Is.True, reply.Body);
        return card["birthYear"]?.GetValue<int>();
    }

    private static string[] Codes(MembershipTestKit.Reply reply) =>
        [.. reply.Json!["classes"]!.AsArray().Select(c => c!["code"]!.GetValue<string>())];

    [TestCase(Teacher)]
    [TestCase(Coordinator)]
    [TestCase(Admin)]
    public async Task The_teacher_a_coordinator_and_an_administrator_see_the_year(int caller)
    {
        await ProfileYearAsync(2018);

        Assert.That(YearOf(await CardAsync(caller)), Is.EqualTo(2018));
    }

    [Test]
    public async Task The_teacher_gets_the_card_with_only_the_classes_they_teach()
    {
        await TestDatabase.ExecuteAsync($"insert into classes.class_students (class_id, token_no, joined_on) values ({Other}, {Student}, current_date)");

        var card = await CardAsync(Teacher);

        Assert.That(card.Status, Is.EqualTo(HttpStatusCode.OK), card.Body);
        Assert.That(Codes(card), Is.EqualTo((string[])["CARD-1"]));
        Assert.That(card.Json!.AsObject().Select(p => p.Key), Is.EqualTo((string[])["token", "name", "gender", "classes", "birthYear"]));
    }

    [TestCase(Classmate)]
    [TestCase(Flagged)]
    [TestCase(OtherTeacher)]
    public async Task A_classmate_a_quiz_flagged_student_and_another_classs_teacher_get_no_card_and_no_year(int caller)
    {
        await ProfileYearAsync(2018);

        var card = await CardAsync(caller);

        Assert.That(card.Status, Is.EqualTo(HttpStatusCode.NotFound), card.Body);
        Assert.That(card.Body, Does.Not.Contain("birthYear"));
    }

    [Test]
    public async Task A_caller_who_may_read_the_class_but_not_change_it_gets_the_card_without_the_key()
    {
        await ProfileYearAsync(2018);

        var card = await CardAsync(Reader);

        Assert.That(card.Status, Is.EqualTo(HttpStatusCode.OK), card.Body);
        Assert.That(card.Json!.AsObject().ContainsKey("birthYear"), Is.False, card.Body);
    }

    [Test]
    public async Task The_latest_registration_wins_over_the_profile()
    {
        await ProfileYearAsync(2018);
        await RegistrationAsync(2001, "2025-06-01T00:00:00Z");
        await RegistrationAsync(2002, "2025-01-01T00:00:00Z");

        Assert.That(YearOf(await CardAsync(Teacher)), Is.EqualTo(2001), "by date, not by id or year");
    }

    [Test]
    public async Task An_implausible_registration_year_is_ignored()
    {
        await RegistrationAsync(2001, "2025-01-01T00:00:00Z");
        await RegistrationAsync(1899, "2025-02-01T00:00:00Z");
        await RegistrationAsync(DateTime.UtcNow.Year + 1, "2025-03-01T00:00:00Z");

        Assert.That(YearOf(await CardAsync(Teacher)), Is.EqualTo(2001));
    }

    [Test]
    public async Task The_first_and_the_current_year_are_plausible()
    {
        await RegistrationAsync(1900, "2025-01-01T00:00:00Z");
        Assert.That(YearOf(await CardAsync(Teacher)), Is.EqualTo(1900));

        await RegistrationAsync(DateTime.UtcNow.Year, "2025-02-01T00:00:00Z");
        Assert.That(YearOf(await CardAsync(Teacher)), Is.EqualTo(DateTime.UtcNow.Year));
    }

    [Test]
    public async Task The_profile_year_is_used_when_no_registration_has_a_plausible_one()
    {
        await ProfileYearAsync(2018);
        await RegistrationAsync(0, "2025-01-01T00:00:00Z");

        Assert.That(YearOf(await CardAsync(Teacher)), Is.EqualTo(2018));
    }

    [Test]
    public async Task With_neither_the_key_is_there_and_null()
    {
        Assert.That(YearOf(await CardAsync(Teacher)), Is.Null);
    }
}
