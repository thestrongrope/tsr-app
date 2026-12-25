using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Identity.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// The categories of the Registrations page (issue 391): the waiting list pinned as it was (REGCAT-R7), newly registered, and removed from a class. The seed of this file: super, gents and ladies administrators
/// (931001 to 931003), a coordinator of gents level 3 (931004), one of both genders (931005), a plain member (931006), a teacher of each gender; gents classes 9701 and 9702 (active) and 9704 (deactivated), ladies class 9703.
/// </summary>
public sealed partial class RegistrationCategoriesTests
{
    private const int Admin = 931001;
    private const int GentsAdmin = 931002;
    private const int LadiesAdmin = 931003;
    private const int Coordinator = 931004;
    private const int Both = 931005;
    private const int Plain = 931006;
    private const int Teacher = 931007;
    private const int LadiesTeacher = 931008;

    private const int ClassA = 9701;
    private const int ClassB = 9702;
    private const int LadiesClass = 9703;
    private const int Closed = 9704;

    private MembershipTestKit kit = null!;
    private readonly FakePdfRenderer renderer = new();

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services =>
    {
        services.AddSingleton<IPdfRenderer>(renderer);
        services.AddSingleton<IFirebaseAccounts>(new FakeFirebase());
    });

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate platform.outbox, classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.student_transfers, classes.class_audit_log, classes.classes restart identity cascade; "
            + "truncate access.class_access_rule_conditions, access.class_access_rules, access.user_permissions restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Rc Admin", "1");
        var gentsAdmin = await MembershipTestKit.AddMemberAsync(GentsAdmin, "Rc Gents Admin", "1");
        var ladiesAdmin = await MembershipTestKit.AddMemberAsync(LadiesAdmin, "Rc Ladies Admin", "2");
        var coordinator = await MembershipTestKit.AddMemberAsync(Coordinator, "Rc Coordinator", "1");
        var both = await MembershipTestKit.AddMemberAsync(Both, "Rc Both", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Rc Plain", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Rc Teacher", "1");
        await MembershipTestKit.AddMemberAsync(LadiesTeacher, "Rc Ladies Teacher", "2");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1), ({gentsAdmin}, 3), ({ladiesAdmin}, 4), ({coordinator}, 5), ({both}, 5); "
            + $"insert into access.class_access_rules (id, token, gender, note) values (1, {Coordinator}, 1, 'rc level 3'), (3, {Both}, 1, 'rc gents level 3'), (4, {Both}, 2, 'rc ladies level 3'); "
            + "insert into access.class_access_rule_conditions (rule_id, field, negate, level_id) values (1, 'level', false, 3), (3, 'level', false, 3), (4, 'level', false, 3); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1), (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, started_on) values "
            + $"({ClassA}, 'RC-A', 1, 'rclink1', 'A', 3, {Teacher}, 1, 'Offline', 'A', {Admin}, date '2025-01-06'), "
            + $"({ClassB}, 'RC-B', 1, 'rclink2', 'B', 1, {Teacher}, 1, 'Offline', 'A', {Admin}, date '2025-01-06'), "
            + $"({LadiesClass}, 'RC-L', 1, 'rclink3', 'L', 3, {LadiesTeacher}, 2, 'Offline', 'A', {Admin}, date '2025-01-06'), "
            + $"({Closed}, 'RC-X', 1, 'rclink4', 'X', 3, {Teacher}, 1, 'Offline', 'I', {Admin}, date '2025-01-06')");
    }

    /// <summary>A person with a profile: mobile, city and a gender. Returns the token, for chaining.</summary>
    private static async Task<int> PersonAsync(int token, string gender = "1", string? name = null)
    {
        var id = await MembershipTestKit.AddMemberAsync(token, name ?? "Rc Person " + token, gender);
        await TestDatabase.ExecuteAsync(
            $"update membership.member_profiles set mobile = '+9100{token}', city = 'Pune', country = 'India', zip = '411001' where user_id = {id}");
        return token;
    }

    private static Task FormAsync(int token, string createdAt = "2025-04-01 10:00:00+00", string status = "Pending", int? forClass = null) => TestDatabase.ExecuteAsync(
        "insert into membership.class_registrations (token, for_classid, status, created_at) values "
        + $"({token}, {forClass?.ToString(CultureInfo.InvariantCulture) ?? "null"}, '{status}', timestamptz '{createdAt}')");

    private static Task EnrolAsync(int token, int classId, string? joined = "2025-01-10", string? removedAt = null, string? reason = null) => TestDatabase.ExecuteAsync(
        "insert into classes.class_students (class_id, token_no, joined_on, status, removed_at, removed_reason) values "
        + $"({classId}, {token}, {(joined is null ? "null" : $"date '{joined}'")}, '{(removedAt is null ? "A" : "I")}', {(removedAt is null ? "null" : $"timestamptz '{removedAt}'")}, {MembershipTestKit.Quote(reason)})");

    private sealed class FakePdfRenderer : IPdfRenderer
    {
        public string? Html { get; private set; }

        public Task<Result<byte[]>> RenderAsync(string html, CancellationToken ct)
        {
            Html = html;
            return Task.FromResult(Result.Ok(Encoding.ASCII.GetBytes("%PDF-fake")));
        }

        public Task<Result<byte[]>> RenderPortraitAsync(string html, CancellationToken ct) => RenderAsync(html, ct);
    }
}
