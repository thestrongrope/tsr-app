using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>REGCAT-R8: newly registered is the waiting list without anyone who has ever had an enrolment.</summary>
public sealed partial class RegistrationCategoriesTests
{
    private const string NewlyPath = "/reports/registrations/newly-registered";

    private async Task<int[]> NewlyAsync(int caller, string query = "")
    {
        var answer = await kit.SendAsync(caller, HttpMethod.Get, NewlyPath + query);
        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        return [.. answer.Json!["registrants"]!.AsArray().Select(r => r!["token"]!.GetValue<int>())];
    }

    [Test]
    public async Task Newly_lists_only_people_who_were_never_in_a_class_newest_first_TC_REGCAT_R8_01_AE6()
    {
        await PersonAsync(931201);
        await FormAsync(931201, "2025-04-01 10:00:00+00", forClass: ClassA);
        await PersonAsync(931202);
        await FormAsync(931202, "2025-04-09 10:00:00+00");
        await PersonAsync(931203);
        await FormAsync(931203);
        await EnrolAsync(931203, ClassA);
        await PersonAsync(931204);
        await FormAsync(931204);
        await EnrolAsync(931204, ClassA, removedAt: "2025-06-01 10:00:00+00");
        await PersonAsync(931205);
        await FormAsync(931205);
        await EnrolAsync(931205, Closed);
        await PersonAsync(931206);

        var answer = await kit.SendAsync(GentsAdmin, HttpMethod.Get, NewlyPath);

        Assert.That(answer.Status, Is.EqualTo(HttpStatusCode.OK), answer.Body);
        Assert.That(answer.Json!["gender"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(answer.Json!["complete"]!.GetValue<bool>(), Is.True);
        Assert.That(await NewlyAsync(GentsAdmin), Is.EqualTo((int[])[931202, 931201]));
        var first = answer.Json!["registrants"]![1]!;
        Assert.That(first["requestedClass"]!.GetValue<string>(), Is.EqualTo("RC-A"));
        Assert.That(first["registeredOn"]!.GetValue<string>(), Is.EqualTo("2025-04-01"));
    }

    [Test]
    public async Task Newly_and_its_file_hold_the_screen_s_columns_TC_REGCAT_R11_01()
    {
        await PersonAsync(931201);
        await TestDatabase.ExecuteAsync(
            "insert into membership.class_registrations (token, for_classid, status, created_at, residence_location, preferred_location, work_location, birth_year, class_level, class_number, profession, islamic_study_years, interests) "
            + $"values (931201, {ClassA}, 'Pending', timestamptz '2025-04-01 10:00:00+00', 'Home', 'Camp', 'Office', 1990, 'Primary', '2', 'R &amp; D', 5, 'Teaching')");

        var table = await TableAsync(GentsAdmin, NewlyPath + "/download?format=xlsx");

        Assert.That(table.Title, Is.EqualTo("Newly registered: Gents"));
        Assert.That(table.Heading, Does.StartWith("As of "));
        Assert.That(table.Disposition, Does.Match("Registrations-new-Gents-[0-9]{8}\\.xlsx"));
        Assert.That(table.Headers, Is.EqualTo((string[])
        [
            "Sr. No.", "Token", "Name", "Status", "Registered On", "For Class", "Email", "Mobile", "Residence", "Location", "Work", "Birth Year", "Level", "Class Number", "Profession", "Islamic Study", "Interests", "City", "Country", "Pincode",
        ]));
        Assert.That(table.Rows.Single(), Is.EqualTo((string[])
        [
            "1", "931201", "Rc Person 931201", "Pending", "2025-04-01", "RC-A", "m931201@example.invalid", "+9100931201", "Home", "Camp", "Office", "1990", "Primary", "2", "R & D", "5", "Teaching", "Pune", "India", "411001",
        ]));
    }
}
