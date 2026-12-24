using System.Globalization;
using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// An extra student's year of birth (issue 410, capability extra-student-birth-year): membership stores it on the profile, PUT /classes/{id}/students/{token} sets, keeps and clears it, and the roster shows it
/// only to a caller who may update the class. Hurl cannot make an extra student except through the bulk add, so the refusals that need other kinds of member are here.
/// </summary>
public sealed class StudentBirthYearTests
{
    private const int Admin = 901501;
    private const int Teacher = 901502;
    private const int Extra = 901511;
    private const int Linked = 901512;
    private const int Real = 901513;
    private const int ClassId = 9951;
    private const string Gents = "9951";
    private const string NotExtra = "A year of birth can only be recorded for an extra student";

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.class_students, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Year Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Year Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Extra, "Extra Student", "1");
        await MembershipTestKit.AddMemberAsync(Linked, "Linked Member", "1");
        await MembershipTestKit.AddMemberAsync(Real, "Real Member", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles (user_id, roleid) values ({admin}, 1)");
        await TestDatabase.ExecuteAsync($"update identity.users set email = '{Extra}@thestrongrope.com', firebase_uid = null where token = {Extra}");
        await TestDatabase.ExecuteAsync($"update identity.users set email = '{Linked}@thestrongrope.com' where token = {Linked}");
        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + $"insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values ({ClassId}, 'BY-1', 1, 'bylink1', 'Year Class', 3, {Teacher}, 1, 'Offline', 'A', {Admin}); "
            + $"insert into classes.class_students (class_id, token_no, joined_on) values ({ClassId}, {Extra}, current_date), ({ClassId}, {Linked}, current_date), ({ClassId}, {Real}, current_date)");
    }

    private Task<MembershipTestKit.Reply> EditAsync(int token, string body, int by = Admin) => kit.SendAsync(by, HttpMethod.Put, $"/classes/{Gents}/students/{token}", body);

    private Task<MembershipTestKit.Reply> RosterAsync(int by) => kit.SendAsync(by, HttpMethod.Get, $"/classes/{Gents}/students");

    private static Task<long> YearIsAsync(int token, string condition) =>
        MembershipTestKit.CountAsync("membership.member_profiles", $"birth_year {condition} and user_id in (select id from identity.users where token = {token})");

    private static Task StoreAsync(int token, int year) =>
        TestDatabase.ExecuteAsync($"update membership.member_profiles set birth_year = {year} where user_id in (select id from identity.users where token = {token})");

    [Test]
    public async Task An_extra_students_year_is_stored_and_answered_without_entering_the_outbox_or_the_waiting_list()
    {
        var reply = await EditAsync(Extra, """{"name": "Extra Student", "birthYear": 2014}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Contain("\"extraStudent\":true,\"birthYear\":2014}"));
        Assert.That(await YearIsAsync(Extra, "= 2014"), Is.EqualTo(1));
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox", "payload::text like '%2014%'"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("membership.class_registrations"), Is.Zero);
    }

    [Test]
    public async Task An_edit_without_the_key_keeps_the_stored_year()
    {
        await StoreAsync(Extra, 2014);

        var reply = await EditAsync(Extra, """{"name": "Extra Student", "notes": "as an older app sends it"}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await YearIsAsync(Extra, "= 2014"), Is.EqualTo(1));
    }

    [TestCase("null")]
    [TestCase("\"\"")]
    public async Task Null_or_empty_text_clears_the_year(string value)
    {
        await StoreAsync(Extra, 2014);

        var reply = await EditAsync(Extra, $$"""{"birthYear": {{value}}}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await YearIsAsync(Extra, "is null"), Is.EqualTo(1));
    }

    [TestCase("1899")]
    [TestCase("next")]
    [TestCase("\"2014\"")]
    [TestCase("2014.5")]
    public async Task Anything_else_is_refused_and_nothing_is_saved(string value)
    {
        var now = DateTime.UtcNow.Year;
        var sent = value == "next" ? (now + 1).ToString(CultureInfo.InvariantCulture) : value;

        var reply = await EditAsync(Extra, $$"""{"name": "Must Not Save", "notes": "no", "birthYear": {{sent}}}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(reply.Body, Does.Contain($"The year of birth must be a whole year from 1900 to {now}"));
        Assert.That(await MembershipTestKit.CountAsync("membership.member_profiles", "name = 'Must Not Save' or birth_year is not null"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("classes.class_students", "notes = 'no'"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.Zero);
    }

    [TestCase(Real)]
    [TestCase(Linked)]
    public async Task A_year_for_a_student_who_is_not_an_extra_student_is_refused_and_nothing_is_saved(int token)
    {
        var reply = await EditAsync(token, """{"name": "Must Not Save", "notes": "no", "birthYear": 2014}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(reply.Body, Does.Contain(NotExtra));
        Assert.That(await MembershipTestKit.CountAsync("membership.member_profiles", "name = 'Must Not Save' or birth_year is not null"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("classes.class_students", "notes = 'no'"), Is.Zero);
        Assert.That(await MembershipTestKit.CountAsync("platform.outbox"), Is.Zero);
    }

    [Test]
    public async Task An_empty_year_for_a_student_who_is_not_an_extra_student_is_not_a_refusal()
    {
        var reply = await EditAsync(Real, """{"birthYear": null}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
    }

    [Test]
    public async Task A_token_shared_with_a_signed_in_row_is_not_an_extra_student()
    {
        await TestDatabase.ExecuteAsync($"insert into identity.users (token, email, firebase_uid) values ({Extra}, 'signed.in@example.invalid', 'uid-shared-year')");

        var reply = await EditAsync(Extra, """{"birthYear": 2014}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That(await MembershipTestKit.CountAsync("membership.member_profiles", "birth_year is not null"), Is.Zero);
    }

    [Test]
    public async Task The_save_that_gives_an_extra_student_an_address_still_takes_the_year_and_the_roster_then_hides_it()
    {
        var reply = await EditAsync(Extra, """{"email": "now.real@example.invalid", "birthYear": 2014}""");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(await YearIsAsync(Extra, "= 2014"), Is.EqualTo(1));
        Assert.That(reply.Body, Does.Not.Contain("2014"), "no longer an extra student");
    }

    [Test]
    public async Task A_caller_without_classes_update_sees_no_year_and_cannot_write_one()
    {
        await StoreAsync(Extra, 2014);

        var asAdmin = await RosterAsync(Admin);
        var asTeacher = await RosterAsync(Teacher);
        var form = await kit.SendAsync(Teacher, HttpMethod.Get, $"/classes/{Gents}/conduction/new");
        var write = await EditAsync(Extra, """{"birthYear": 2000}""", Teacher);

        Assert.That(asAdmin.Body, Does.Contain("\"birthYear\":2014"));
        Assert.That(asTeacher.Status, Is.EqualTo(HttpStatusCode.OK), asTeacher.Body);
        Assert.That(asTeacher.Body, Does.Contain("\"birthYear\":null").And.Not.Contain("2014"));
        Assert.That(form.Status, Is.EqualTo(HttpStatusCode.OK), form.Body);
        Assert.That(form.Body, Does.Contain("Extra Student").And.Not.Contain("birthYear").And.Not.Contain("2014"));
        Assert.That(write.Status, Is.EqualTo(HttpStatusCode.Forbidden), write.Body);
        Assert.That(await YearIsAsync(Extra, "= 2014"), Is.EqualTo(1));
    }

    [Test]
    public async Task A_members_own_profile_answer_does_not_carry_the_year()
    {
        await StoreAsync(Real, 2014);

        var reply = await kit.SendAsync(Real, HttpMethod.Get, "/me");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(reply.Body, Does.Not.Contain("birth").IgnoreCase.And.Not.Contain("2014"));
    }
}
