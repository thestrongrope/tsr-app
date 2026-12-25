using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;
using Tsr.Identity.Api;

namespace Tsr.Db.Tests;

/// <summary>Removed from a class (REGCAT-R2 to R4, R9, R10): who is listed, with which class, and what is shown.</summary>
public sealed partial class RegistrationCategoriesTests
{
    private const string RemovedPath = "/reports/registrations/removed";

    private async Task<JsonArray> RemovedAsync(int caller = GentsAdmin, string query = "")
    {
        var answer = await kit.SendAsync(caller, HttpMethod.Get, RemovedPath + query);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        return answer.Json!["people"]!.AsArray();
    }

    private static int[] Tokens(JsonArray people) => [.. people.Select(p => p!["token"]!.GetValue<int>())];

    private static string? Text(JsonNode node, string name) => node[name]?.GetValue<string>();

    private async Task OkAsync(string path, string body)
    {
        var reply = await kit.SendAsync(Admin, HttpMethod.Post, path, body);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), path + " " + reply.Body);
    }

    [Test]
    public async Task A_removed_person_has_their_details_and_the_class_left_and_earlier_classes_TC_REGCAT_R3_01_AE2()
    {
        await PersonAsync(931301);
        await TestDatabase.ExecuteAsync(
            "insert into membership.class_registrations (token, for_classid, status, created_at, residence_location, preferred_location, work_location, birth_year, class_level, class_number, profession, islamic_study_years, interests) "
            + $"values (931301, {ClassA}, 'Accepted', timestamptz '2025-04-01 10:00:00+00', 'Home', 'Camp', 'Office', 1990, 'Primary', '2', 'R &amp; D', 5, 'Teaching')");
        await EnrolAsync(931301, ClassA, "2025-01-01", "2025-03-05 10:00:00+00", "moved away");
        await EnrolAsync(931301, ClassB, "2025-04-01", "2025-06-11 23:30:00+00", "stopped &amp; left");

        var person = (await RemovedAsync()).Single()!;

        var expected = JsonNode.Parse(
            """
            {"token":931301,"name":"Rc Person 931301","email":"m931301@example.invalid","mobile":"+9100931301","city":"Pune","country":"India","zip":"411001","requestedClass":"RC-A",
             "residenceLocation":"Home","preferredLocation":"Camp","workLocation":"Office","birthYear":1990,"classLevel":"Primary","classNumber":"2","profession":"R & D","islamicStudyYears":"5",
             "interests":"Teaching","registeredOn":"2025-04-01","classCode":"RC-B","teacherName":"Rc Teacher","joinedOn":"2025-04-01","leftOn":"2025-06-11","days":71,"reason":"stopped &amp; left",
             "earlierClasses":[{"classCode":"RC-A","teacherName":"Rc Teacher","joinedOn":"2025-01-01","leftOn":"2025-03-05","days":63,"reason":"moved away"}]}
            """)!;
        Assert.That(JsonNode.DeepEquals(person, expected), Is.True, person.ToJsonString());
    }

    [Test]
    public async Task Removal_by_hand_by_deactivation_and_after_a_transfer_each_lists_the_person_once_TC_REGCAT_R2_01_AE4_A4()
    {
        await PersonAsync(931311);
        await PersonAsync(931312);
        await PersonAsync(931313);
        await EnrolAsync(931311, ClassA);
        await EnrolAsync(931312, ClassB);
        await EnrolAsync(931313, ClassA);

        await OkAsync($"/classes/{ClassA}/students/931311/remove", """{"reason": "by hand"}""");
        await OkAsync($"/classes/{ClassA}/students/931313/transfer", $$"""{"toClassId": {{ClassB}}, "type": "promotion", "reason": "ready"}""");
        Assert.That(Tokens(await RemovedAsync()), Is.EqualTo((int[])[931311]), "a transferred person who is active in the new class is not listed (A4)");

        await OkAsync($"/classes/{ClassB}/deactivate", """{"type": "shutdown", "effectiveDate": "2026-01-01", "reason": "no teacher"}""");

        var people = await RemovedAsync();
        Assert.That(Tokens(people), Is.EquivalentTo((int[])[931311, 931312, 931313]));
        var deactivated = people.Single(p => p!["token"]!.GetValue<int>() == 931312)!;
        Assert.That(Text(deactivated, "classCode"), Is.EqualTo("RC-B"), "the deactivated class is still named");
        Assert.That(Text(deactivated, "reason"), Is.EqualTo("Class deactivated: no teacher"));
        var moved = people.Single(p => p!["token"]!.GetValue<int>() == 931313)!;
        Assert.That(Text(moved, "classCode"), Is.EqualTo("RC-B"));
        Assert.That(moved["earlierClasses"]!.AsArray().Select(e => Text(e!, "classCode")), Is.EqualTo((string[])["RC-A"]));
        Assert.That(Text(moved["earlierClasses"]![0]!, "reason"), Is.EqualTo($"Promotion to class #{ClassB}: ready"));
    }

    [Test]
    public async Task The_last_class_is_the_latest_removal_and_ties_go_to_the_newest_row_with_one_entry_per_class_TC_REGCAT_R4_01()
    {
        await PersonAsync(931321);
        await EnrolAsync(931321, ClassA, "2024-01-01", "2025-05-01 10:00:00+00", "older row of A");
        await EnrolAsync(931321, ClassB, "2024-02-01", "2025-05-01 10:00:00+00", "tied, newer than A's first row");
        await EnrolAsync(931321, ClassA, "2024-03-01", "2025-05-01 10:00:00+00", "newest row of A");

        var person = (await RemovedAsync()).Single()!;

        Assert.That(Text(person, "classCode"), Is.EqualTo("RC-A"));
        Assert.That(Text(person, "joinedOn"), Is.EqualTo("2024-03-01"));
        Assert.That(person["earlierClasses"]!.AsArray().Select(e => Text(e!, "classCode")), Is.EqualTo((string[])["RC-B"]));
    }

    [Test]
    public async Task Every_earlier_class_is_listed_newest_first_TC_REGCAT_R4_02()
    {
        await PersonAsync(931322);
        await TestDatabase.ExecuteAsync(
            "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) "
            + $"select 9800 + n, 'RC-M' || n, 1, 'rcm' || n, 'M', 3, {Teacher}, 1, 'Offline', 'I', {Admin} from generate_series(1, 25) n; "
            + "insert into classes.class_students (class_id, token_no, joined_on, status, removed_at) "
            + "select 9800 + n, 931322, date '2024-01-01', 'I', timestamptz '2024-01-01' + make_interval(days => n) from generate_series(1, 25) n");

        var person = (await RemovedAsync()).Single()!;

        Assert.That(Text(person, "classCode"), Is.EqualTo("RC-M25"));
        Assert.That(person["earlierClasses"]!.AsArray().Select(e => Text(e!, "classCode")), Is.EqualTo(Enumerable.Range(1, 24).Reverse().Select(n => "RC-M" + n)));
    }

    [Test]
    public async Task People_are_ordered_by_the_day_they_left_newest_first_TC_REGCAT_R2_02()
    {
        await PersonAsync(931323);
        await PersonAsync(931324);
        await EnrolAsync(931323, ClassA, removedAt: "2025-02-01 10:00:00+00");
        await EnrolAsync(931324, ClassA, removedAt: "2025-09-01 10:00:00+00");

        Assert.That(Tokens(await RemovedAsync()), Is.EqualTo((int[])[931324, 931323]));
    }

    [Test]
    public async Task An_unrecorded_or_impossible_joined_date_leaves_the_time_unknown_TC_REGCAT_R9_01_AE8()
    {
        await PersonAsync(931331);
        await PersonAsync(931332);
        await PersonAsync(931333);
        await EnrolAsync(931331, ClassA, null, "2025-03-05 10:00:00+00");
        await EnrolAsync(931332, ClassA, "2025-03-06", "2025-03-05 10:00:00+00");
        await EnrolAsync(931333, ClassA, "2025-03-05", "2025-03-05 10:00:00+00");

        var people = (await RemovedAsync()).ToDictionary(p => p!["token"]!.GetValue<int>(), p => p!);

        Assert.That((Text(people[931331], "joinedOn"), people[931331]["days"]), Is.EqualTo(((string?)null, (JsonNode?)null)));
        Assert.That(people[931332]["days"], Is.Null);
        Assert.That(people[931333]["days"]!.GetValue<int>(), Is.Zero);
        var table = await TableAsync(GentsAdmin, RemovedPath + "/download?format=xlsx");
        var row = table.Row("931331");
        Assert.That((row["Joined"], row["Time In Class"], row["Reason"]), Is.EqualTo(("Unknown", "Unknown", "Not recorded")));
        Assert.That(table.Row("931333")["Time In Class"], Is.EqualTo("0 days"));
    }

    [Test]
    public async Task Someone_active_restored_or_placed_again_is_in_neither_new_category_TC_REGCAT_R10_01_AE1_AE3()
    {
        await PersonAsync(931341);
        await FormAsync(931341);
        await EnrolAsync(931341, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await EnrolAsync(931341, ClassB);
        await PersonAsync(931342);
        await FormAsync(931342);
        await EnrolAsync(931342, ClassA, removedAt: "2025-03-05 10:00:00+00");

        await OkAsync($"/classes/{ClassA}/students/931342/restore", "{}");

        Assert.That(Tokens(await RemovedAsync()), Is.Empty);
        Assert.That(await NewlyAsync(GentsAdmin), Is.Empty);
    }

    [Test]
    public async Task An_open_row_in_a_closed_class_is_not_active_TC_REGCAT_R2_03()
    {
        await PersonAsync(931343);
        await EnrolAsync(931343, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await EnrolAsync(931343, Closed);
        await PersonAsync(931344);
        await EnrolAsync(931344, Closed);

        var people = await RemovedAsync();

        Assert.That(Tokens(people), Is.EqualTo((int[])[931343]));
        Assert.That(Text(people[0]!, "classCode"), Is.EqualTo("RC-A"));
    }

    [Test]
    public async Task A_new_registration_after_removal_stays_under_removed_TC_REGCAT_AE5_01()
    {
        await PersonAsync(931351);
        await EnrolAsync(931351, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await FormAsync(931351, "2025-09-01 10:00:00+00");

        Assert.That(await NewlyAsync(GentsAdmin), Is.Empty);
        Assert.That(Tokens(await RemovedAsync()), Is.EqualTo((int[])[931351]));
    }

    [Test]
    public async Task A_person_without_a_form_is_listed_with_no_registration_details_TC_REGCAT_A2_01()
    {
        await PersonAsync(931352);
        await EnrolAsync(931352, ClassA, removedAt: "2025-03-05 10:00:00+00");

        var person = (await RemovedAsync()).Single()!;

        foreach (var field in (string[])["requestedClass", "registeredOn", "residenceLocation", "preferredLocation", "workLocation", "birthYear", "classLevel", "classNumber", "profession", "islamicStudyYears", "interests"])
        {
            Assert.That(person[field], Is.Null, field);
        }
    }

    [Test]
    public async Task A_person_on_both_lists_reads_the_same_details_on_each_TC_REGCAT_A5_01()
    {
        await PersonAsync(931353);
        await TestDatabase.ExecuteAsync(
            "insert into membership.class_registrations (token, for_classid, status, created_at, residence_location, preferred_location, work_location, birth_year, class_level, class_number, profession, islamic_study_years, interests) "
            + $"values (931353, {ClassB}, 'Accepted', timestamptz '2025-04-01 10:00:00+00', 'Home', 'Camp', 'Office', 1990, 'Primary', '2', 'Engineer', 5, 'Teaching')");
        await FormAsync(931353, "2025-05-01 10:00:00+00", "Accepted");
        await EnrolAsync(931353, ClassA, removedAt: "2025-06-05 10:00:00+00");

        var removed = (await RemovedAsync()).Single()!;
        var waiting = (await kit.SendAsync(GentsAdmin, HttpMethod.Get, "/reports/registrations")).Json!["registrants"]!.AsArray().Single()!;

        foreach (var field in (string[])["requestedClass", "registeredOn", "residenceLocation", "preferredLocation", "workLocation", "birthYear", "classLevel", "classNumber", "profession", "islamicStudyYears", "interests", "city", "country", "zip", "email", "mobile", "name"])
        {
            Assert.That(removed[field]?.ToJsonString(), Is.EqualTo(waiting[field]?.ToJsonString()), field);
        }

        Assert.That(Text(removed, "profession"), Is.EqualTo("Engineer"), "the blank second form does not hide the first");
    }

    [Test]
    public async Task The_exclusions_of_the_waiting_list_apply_and_only_removed_keeps_a_person_with_no_email_TC_REGCAT_A3_01()
    {
        await PersonAsync(931361);
        await FormAsync(931361, status: "Rejected");
        await EnrolAsync(931361, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await PersonAsync(931362);
        await TestDatabase.ExecuteAsync("update identity.users set email = '931362@TheStrongRope.com' where token = 931362");
        await EnrolAsync(931362, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await FormAsync(931363);
        await EnrolAsync(931363, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await PersonAsync(931364);
        await TestDatabase.ExecuteAsync("update identity.users set email = null where token = 931364");
        await EnrolAsync(931364, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await PersonAsync(931365);
        await TestDatabase.ExecuteAsync("update identity.users set email = null where token = 931365");
        await FormAsync(931365);
        await PersonAsync(931366);
        await FormAsync(931366);
        await EnrolAsync(931366, ClassA, removedAt: "2025-03-05 10:00:00+00");
        await PersonAsync(931367);
        await FormAsync(931367);
        foreach (var erased in (int[])[931366, 931367])
        {
            var request = await TestDeletionKit.AddRequestAsync(erased);
            await OkAsync($"/admin/deletion-requests/{request}/complete", "{}");
        }

        var people = await RemovedAsync();

        Assert.That(Tokens(people), Is.EqualTo((int[])[931364]));
        Assert.That(people[0]!["email"], Is.Null);
        Assert.That(await NewlyAsync(GentsAdmin), Is.Empty);
        Assert.That((await kit.SendAsync(GentsAdmin, HttpMethod.Get, "/reports/registrations")).Json!["registrants"]!.AsArray(), Is.Empty);
    }

    /// <summary>A link leaves a retired number behind, which the next new member's token would count (the sign-in tests).</summary>
    [TearDown]
    public Task ForgetAliasesAsync() => TestDatabase.ExecuteAsync("truncate identity.token_aliases");

    [Test]
    public async Task After_the_extra_student_link_only_the_kept_number_carries_the_removals_TC_REGCAT_ALIAS_01()
    {
        await LinkKit.SeedAsync();
        await EnrolAsync(LinkKit.Extra, LinkKit.ClassA, removedAt: "2025-03-05 10:00:00+00", reason: "left");

        var linked = await kit.SendAsync(LinkKit.Admin, HttpMethod.Post, LinkKit.Path(LinkKit.Extra, LinkKit.Member), """{"resolutions":[]}""");
        Assert.That(linked.Status, Is.EqualTo(HttpStatusCode.OK), linked.Body);

        Assert.That(Tokens(await RemovedAsync(LinkKit.Admin)), Is.EqualTo((int[])[LinkKit.Member]));
    }
}
