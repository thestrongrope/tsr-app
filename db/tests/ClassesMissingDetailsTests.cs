using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// GET /admin/classes/missing-details (issue 389, GAPS-R1 to R3): the active classes with no start date, no language or no city (a blank city counts as none), what each lacks, the caller's reach
/// as the class list applies it (all, one gender, assigned classes), and a refusal for a caller who cannot update classes.
/// </summary>
public sealed class ClassesMissingDetailsTests
{
    private const string Route = "/admin/classes/missing-details";
    private const int SuperAdmin = 901401;
    private const int GentsAdmin = 901402;
    private const int Coordinator = 901403;
    private const int IdleCoordinator = 901404;
    private const int Teacher = 901405;
    private const int NoStart = 9941;
    private const int NoLanguage = 9942;
    private const int NoCity = 9943;
    private const int BlankCity = 9944;
    private const int Complete = 9945;
    private const int Closed = 9946;
    private const int LadiesAllThree = 9947;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.class_audit_log, classes.class_schedule_topics, classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        var superAdmin = await MembershipTestKit.AddMemberAsync(SuperAdmin, "Gap Super", "1");
        var gents = await MembershipTestKit.AddMemberAsync(GentsAdmin, "Gap Gents Admin", "1");
        var coordinator = await MembershipTestKit.AddMemberAsync(Coordinator, "Gap Coordinator", "2");
        var idle = await MembershipTestKit.AddMemberAsync(IdleCoordinator, "Gap Idle Coordinator", "2");
        await MembershipTestKit.AddMemberAsync(Teacher, "Gap Teacher", "1");
        await TestDatabase.ExecuteAsync(
            "truncate access.class_access_rule_conditions, access.class_access_rules restart identity cascade; "
            + $"insert into access.user_roles (user_id, roleid) values ({superAdmin}, 1), ({gents}, 3), ({coordinator}, 5), ({idle}, 5); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 2, 'ladies level 3'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, level_id) values (1, 'level', false, 3); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, started_on, city) values "
            + $"({NoStart}, 'GP-1', 1, 'gplink1', 'No Start', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}, null, 'Pune'), "
            + $"({NoLanguage}, 'GP-2', null, 'gplink2', 'No Language', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}, '2026-01-05', 'Pune'), "
            + $"({NoCity}, 'GP-3', 1, 'gplink3', 'No City', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}, '2026-01-05', null), "
            + $"({BlankCity}, 'GP-4', 1, 'gplink4', 'Blank City', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}, '2026-01-05', '   '), "
            + $"({Complete}, 'GP-5', 1, 'gplink5', 'Complete', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}, '2026-01-05', 'Pune'), "
            + $"({Closed}, 'GP-6', null, 'gplink6', 'Closed', 3, {Teacher}, 1, 'Offline', 'I', {Teacher}, null, null), "
            + $"({LadiesAllThree}, 'GP-7', null, 'gplink7', 'Ladies All Three', 3, {Teacher}, 2, 'Offline', 'A', {Teacher}, null, null)");
    }

    private static List<int> IdsOf(MembershipTestKit.Reply reply) =>
        reply.Json!["classes"]!.AsArray().Select(c => c!["id"]!.GetValue<int>()).ToList();

    private static string MissingOf(MembershipTestKit.Reply reply, int id) =>
        reply.Json!["classes"]!.AsArray().Single(c => c!["id"]!.GetValue<int>() == id)!["missing"]!.AsArray().Select(m => m!.GetValue<string>()).Aggregate(string.Empty, (all, one) => all.Length == 0 ? one : all + "," + one);

    [Test]
    public async Task A_super_admin_lists_each_active_class_with_a_missing_detail_and_what_it_lacks()
    {
        var reply = await kit.SendAsync(SuperAdmin, HttpMethod.Get, Route);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(IdsOf(reply), Is.EqualTo(new[] { NoStart, NoLanguage, NoCity, BlankCity, LadiesAllThree }));
        Assert.That(MissingOf(reply, NoStart), Is.EqualTo("startDate"));
        Assert.That(MissingOf(reply, NoLanguage), Is.EqualTo("language"));
        Assert.That(MissingOf(reply, NoCity), Is.EqualTo("city"));
        Assert.That(MissingOf(reply, BlankCity), Is.EqualTo("city"), "a city of spaces is missing");
        Assert.That(MissingOf(reply, LadiesAllThree), Is.EqualTo("startDate,language,city"));
    }

    [Test]
    public async Task A_row_names_the_class_its_level_and_its_teacher()
    {
        var reply = await kit.SendAsync(SuperAdmin, HttpMethod.Get, Route);

        var row = reply.Json!["classes"]!.AsArray().Single(c => c!["id"]!.GetValue<int>() == NoStart)!;
        Assert.That(row["code"]!.GetValue<string>(), Is.EqualTo("GP-1"));
        Assert.That(row["name"]!.GetValue<string>(), Is.EqualTo("No Start"));
        Assert.That(row["level"]!.GetValue<string>(), Is.EqualTo("MIQDAD"));
        Assert.That(row["teacher"]!.GetValue<string>(), Is.EqualTo("Gap Teacher"));
    }

    [Test]
    public async Task A_class_with_every_detail_and_a_closed_class_are_not_listed()
    {
        var reply = await kit.SendAsync(SuperAdmin, HttpMethod.Get, Route);

        Assert.That(IdsOf(reply), Does.Not.Contain(Complete));
        Assert.That(IdsOf(reply), Does.Not.Contain(Closed));
    }

    [Test]
    public async Task When_nothing_is_missing_the_list_is_empty()
    {
        await TestDatabase.ExecuteAsync("update classes.classes set started_on = '2026-01-05', language_id = 1, city = 'Pune' where status = 'A'");

        var reply = await kit.SendAsync(SuperAdmin, HttpMethod.Get, Route);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(IdsOf(reply), Is.Empty);
    }

    [Test]
    public async Task A_gender_admin_sees_only_the_classes_of_their_gender()
    {
        var reply = await kit.SendAsync(GentsAdmin, HttpMethod.Get, Route);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(IdsOf(reply), Is.EqualTo(new[] { NoStart, NoLanguage, NoCity, BlankCity }));
    }

    [Test]
    public async Task A_coordinator_sees_only_the_classes_assigned_to_them()
    {
        var reply = await kit.SendAsync(Coordinator, HttpMethod.Get, Route);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(IdsOf(reply), Is.EqualTo(new[] { LadiesAllThree }));
    }

    [Test]
    public async Task A_coordinator_with_no_assigned_class_sees_an_empty_list()
    {
        var reply = await kit.SendAsync(IdleCoordinator, HttpMethod.Get, Route);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That(IdsOf(reply), Is.Empty);
    }

    [Test]
    public async Task A_caller_who_cannot_update_classes_is_refused()
    {
        var reply = await kit.SendAsync(Teacher, HttpMethod.Get, Route);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.Forbidden), reply.Body);
        Assert.That(reply.Json!["detail"]!.GetValue<string>(), Is.Not.Empty);
    }
}
