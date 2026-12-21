using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// VERSE: the surah and verse of a class's latest conducted session that records a surah, as <c>lastRecitation</c> {surah, surahName, verse} on GET /classes/{id} (the class's teacher; a student gets null)
/// and on GET /classes/{id}/conduction/new, and null where no conducted session records a surah.
/// </summary>
public sealed class LastRecitationTests
{
    private const int Admin = 904101;
    private const int Teacher = 904102;
    private const int Student = 904103;
    private const int WithSessions = 9841;
    private const int NoSessions = 9842;
    private const int NoSurah = 9843;

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate classes.class_sessions, classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        var admin = await MembershipTestKit.AddMemberAsync(Admin, "Lr Admin", "1");
        await MembershipTestKit.AddMemberAsync(Teacher, "Lr Teacher", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Lr Student", "1");
        await TestDatabase.ExecuteAsync(
            $"insert into access.user_roles (user_id, roleid) values ({admin}, 1); "
            + "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into content.holy_quran (id, surah, arabic, verses) values (3, 'Aal-e-Imran', 'x', 200) on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({WithSessions}, 'LR-1', 1, 'lrlnk1', 'Lr With', 3, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({NoSessions}, 'LR-2', 1, 'lrlnk2', 'Lr None', 3, {Teacher}, 1, 'Offline', 'A', {Admin}), "
            + $"({NoSurah}, 'LR-3', 1, 'lrlnk3', 'Lr No Surah', 3, {Teacher}, 1, 'Offline', 'A', {Admin}); "
            + $"insert into classes.class_students (class_id, token_no, joined_on) values ({WithSessions}, {Student}, date '2025-01-06'); "
            + "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, quran_recitation_surah, quran_recitation_verse, created_by) values "
            + $"({WithSessions}, {Teacher}, date '2026-01-01', 1, 2, 5, {Admin}), "
            + $"({WithSessions}, {Teacher}, date '2026-02-01', 1, 3, 10, {Admin}), "
            + $"({WithSessions}, {Teacher}, date '2026-03-01', 0, 4, 1, {Admin}), "
            + $"({WithSessions}, {Teacher}, date '2026-04-01', 1, null, null, {Admin}), "
            + $"({NoSurah}, {Teacher}, date '2026-01-01', 1, null, null, {Admin}), "
            + $"({NoSurah}, {Teacher}, date '2026-02-01', 1, 0, 0, {Admin})");
    }

    private async Task<JsonNode?> RecitationAsync(int caller, string path)
    {
        var reply = await kit.SendAsync(caller, HttpMethod.Get, path);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var body = JsonNode.Parse(reply.Body)!.AsObject();
        Assert.That(body.ContainsKey("lastRecitation"), Is.True, "the key is always present");
        return body["lastRecitation"];
    }

    [Test]
    public async Task The_class_and_the_new_form_carry_the_latest_conducted_session_that_records_a_surah()
    {
        foreach (var path in new[] { $"/classes/{WithSessions}", $"/classes/{WithSessions}/conduction/new" })
        {
            var recitation = await RecitationAsync(Teacher, path);

            Assert.That((int)recitation!["surah"]!, Is.EqualTo(3), path);
            Assert.That((string)recitation["surahName"]!, Is.EqualTo("Aal-e-Imran"), path);
            Assert.That((int)recitation["verse"]!, Is.EqualTo(10), path);
        }
    }

    [Test]
    public async Task A_class_with_no_session_or_no_recorded_surah_has_none()
    {
        foreach (var classId in new[] { NoSessions, NoSurah })
        {
            Assert.That(await RecitationAsync(Teacher, $"/classes/{classId}"), Is.Null, $"class {classId}");
            Assert.That(await RecitationAsync(Teacher, $"/classes/{classId}/conduction/new"), Is.Null, $"class {classId}");
        }
    }

    [Test]
    public async Task A_student_of_the_class_is_not_shown_it()
    {
        Assert.That(await RecitationAsync(Student, $"/classes/{WithSessions}"), Is.Null);
    }
}
