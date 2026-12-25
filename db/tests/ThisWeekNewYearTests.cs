using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// This Week over New Year: from Sunday 3 to Saturday 9 January 2027 the last completed week is 27 December to 2 January, whole. The week shown, the class forms, the classes held and the class's own weeks all use it
/// (the calendar table cuts that week in two, and the lists then came from another week than the one shown).
/// World: gents classes 9711 (a class held on 30 December) and 9712 (no form after 22 December).
/// </summary>
public sealed class ThisWeekNewYearTests
{
    private const int Admin = 901731;
    private const int Teacher = 901732;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.outbox, classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Ny Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Ny Teacher", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, started_on) values "
            + $"(9711, 'NY-1', 1, 'nylink1', 'Ny One', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, date '2025-01-06'), "
            + $"(9712, 'NY-2', 1, 'nylink2', 'Ny Two', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, date '2025-01-06'); "
            + "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, created_by) values "
            + $"(9711, {Teacher}, date '2026-12-30', 1, {Admin}), (9712, {Teacher}, date '2026-12-22', 1, {Admin})");
    }

    [TestCase("2027-01-03")]
    [TestCase("2027-01-05")]
    [TestCase("2027-01-08")]
    [TestCase("2027-01-09")]
    public async Task The_week_shown_is_whole_and_every_list_is_of_that_week(string today)
    {
        using var kit = new MembershipTestKit(services => services.AddSingleton<TimeProvider>(new FixedClock(DateTimeOffset.Parse(today + "T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture))));

        var review = await kit.SendAsync(Admin, HttpMethod.Get, "/reports/this-week?gender=1");
        Assert.That(review.Status, Is.EqualTo(HttpStatusCode.OK), review.Body);
        Assert.That(review.Json!["week"]!.ToJsonString(), Is.EqualTo("""{"from":"2026-12-27","to":"2027-01-02"}"""));
        Assert.That(Codes(review.Json, "met"), Is.EqualTo((string[])["NY-1"]));
        Assert.That(Codes(review.Json, "cform"), Is.EqualTo((string[])["NY-2"]));

        var one = await kit.SendAsync(Admin, HttpMethod.Get, "/reports/this-week/class/9711");
        Assert.That(one.Status, Is.EqualTo(HttpStatusCode.OK), one.Body);
        var newest = one.Json!["weeks"]![0]!;
        Assert.That((newest["from"]!.GetValue<string>(), newest["to"]!.GetValue<string>()), Is.EqualTo(("2026-12-27", "2027-01-02")));
    }

    private static IEnumerable<string> Codes(JsonNode answer, string stage) => answer["stages"]![stage]!.AsArray().Select(r => r!["code"]!.GetValue<string>());
}
