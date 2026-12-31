using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Content.Api.Domain;

namespace Tsr.Db.Tests;

/// <summary>GET /video-guides: each group gets its own guides and no others (VID-R1, VID-R2, VID-R3, VID-R8), on sample entries with one audience each.</summary>
public sealed class VideoGuidesTests
{
    private const int Admin = 902901;
    private const int Teacher = 902902;
    private const int ClassAdmin = 902903;
    private const int CcAdmin = 902904;
    private const int Plain = 902905;

    private const string Members = "members";
    private const string Teachers = "teachers";
    private const string ClassAdmins = "class-admins";
    private const string CcAdmins = "cc-admins";

    private static readonly VideoGuideList Sample = new(
    [
        Entry(Members),
        Entry(Teachers),
        Entry(ClassAdmins),
        Entry(CcAdmins),
    ]);

    private MembershipTestKit kit = null!;

    private int ccAdminId;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit(services => services.AddSingleton(Sample));

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate classes.class_attendance, classes.class_sessions, classes.class_schedules, classes.class_students, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Vg Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Vg Teacher", "1");
        await MembershipTestKit.AddMemberAsync(ClassAdmin, "Vg Class Admin", "1");
        ccAdminId = await MembershipTestKit.AddMemberAsync(CcAdmin, "Vg Cc Admin", "1");
        await MembershipTestKit.AddMemberAsync(Plain, "Vg Plain", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1), ({ccAdminId}, 5); "
            + "insert into classes.class_levels (id, code, name, sort_order) values (1, 'SM', 'SALMAN', 1) on conflict (id) do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by, started_on) values "
            + $"(9901, 'VG-G-1', 1, 'vglink1', 'Vg Open', 1, {Teacher}, 1, 'Offline', 'A', {Admin}, date '2025-01-06'); "
            + "insert into classes.class_students (class_id, token_no, joined_on, mcq_admin) values "
            + $"(9901, {ClassAdmin}, date '2025-01-06', 1), (9901, {Plain}, date '2025-01-06', 0)");
    }

    [TestCase(Plain, new[] { Members }, TestName = "A plain member gets the members entry only")]
    [TestCase(Teacher, new[] { Members, Teachers }, TestName = "A teacher gets the members and teachers entries")]
    [TestCase(ClassAdmin, new[] { Members, ClassAdmins }, TestName = "A class admin gets the members and class admins entries")]
    [TestCase(CcAdmin, new[] { Members, CcAdmins }, TestName = "A CC admin gets the members and CC admins entries")]
    [TestCase(Admin, new[] { Members, Teachers, ClassAdmins, CcAdmins }, TestName = "A super admin gets every entry")]
    public async Task Each_group_gets_its_own(int caller, string[] expected)
    {
        Assert.That(await TitlesAsync(caller), Is.EqualTo(expected));
    }

    [Test]
    public async Task The_answer_is_title_description_and_address_without_the_audiences()
    {
        var reply = await kit.SendAsync(Plain, HttpMethod.Get, "/video-guides");

        Assert.That(reply.Body, Is.EqualTo("""[{"title":"members","description":"About members","url":"https://media.example.invalid/members.mp4"}]"""));
    }

    [Test]
    public async Task A_signed_out_caller_and_a_guest_get_no_guide()
    {
        await TestDatabase.ExecuteAsync(
            "insert into identity.users (token, email, firebase_uid) values (0, 'm0@example.invalid', 'uid-0')");

        var signedOut = await kit.SendUnsignedAsync(HttpMethod.Get, "/video-guides");
        var guest = await kit.SendAsync(0, HttpMethod.Get, "/video-guides");

        Assert.That((signedOut.Status, signedOut.Detail), Is.EqualTo((HttpStatusCode.Unauthorized, "Not authenticated")));
        Assert.That((guest.Status, guest.Detail), Is.EqualTo((HttpStatusCode.Forbidden, "Registration incomplete")));
    }

    [Test]
    public async Task Leaving_a_group_takes_its_guides_away_on_the_next_request()
    {
        Assert.That(await TitlesAsync(Teacher), Does.Contain(Teachers));
        Assert.That(await TitlesAsync(ClassAdmin), Does.Contain(ClassAdmins));
        Assert.That(await TitlesAsync(CcAdmin), Does.Contain(CcAdmins));

        await TestDatabase.ExecuteAsync(
            $"update classes.classes set teacher = {Admin} where id = 9901; "
            + $"update classes.class_students set mcq_admin = 0 where token_no = {ClassAdmin}; "
            + $"delete from access.user_roles where user_id = {ccAdminId}");

        Assert.Multiple(async () =>
        {
            Assert.That(await TitlesAsync(Teacher), Is.EqualTo(new[] { Members }));
            Assert.That(await TitlesAsync(ClassAdmin), Is.EqualTo(new[] { Members }));
            Assert.That(await TitlesAsync(CcAdmin), Is.EqualTo(new[] { Members }));
        });
    }

    private async Task<string[]> TitlesAsync(int caller)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, "/video-guides");
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return [.. reply.Json!.AsArray().Select(g => g!["title"]!.GetValue<string>())];
    }

    private static VideoGuide Entry(string audience) =>
        new(audience, "About " + audience, $"https://media.example.invalid/{audience}.mp4", [audience]);
}
