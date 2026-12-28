using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>REGCAT-R7: the answers and files the store builds read, pinned before the waiting list's query was touched.</summary>
public sealed partial class RegistrationCategoriesTests
{
    private static async Task SeedWaitingAsync()
    {
        await PersonAsync(931101);
        await FormAsync(931101, "2025-04-01 10:00:00+00", forClass: ClassA);
        await PersonAsync(931102);
        await FormAsync(931102, "2025-04-02 10:00:00+00");
        await EnrolAsync(931102, ClassA);
        await PersonAsync(931103);
        await FormAsync(931103, "2025-04-03 10:00:00+00", "Accepted");
        await EnrolAsync(931103, ClassB, removedAt: "2025-06-01 10:00:00+00", reason: "moved away");
        await PersonAsync(931104);
        await FormAsync(931104, "2025-04-04 10:00:00+00", "Accepted");
        await EnrolAsync(931104, Closed);
    }

    private async Task<string[]> CellsAsync(string path)
    {
        var file = await kit.DownloadAsync(GentsAdmin, path);
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK), file.Text);
        using var book = file.Workbook();
        return [.. book.Worksheet(1).RowsUsed().Where(r => r.RowNumber() >= 4).Select(r => string.Join('|', r.CellsUsed().Select(c => c.GetString())))];
    }

    [Test]
    public async Task The_waiting_answer_and_both_downloads_keep_their_people_and_fields_TC_REGCAT_R7_01()
    {
        await SeedWaitingAsync();

        var screen = await kit.SendAsync(GentsAdmin, HttpMethod.Get, "/reports/registrations");

        Assert.That(screen.Body, Is.EqualTo(
            "{\"gender\":1,\"registrants\":["
            + "{\"id\":4,\"token\":931104,\"name\":\"Rc Person 931104\",\"status\":\"Accepted\",\"registeredOn\":\"2025-04-04\",\"requestedClass\":null,\"email\":\"m931104@example.invalid\",\"mobile\":\"+9100931104\",\"residenceLocation\":null,\"preferredLocation\":null,\"workLocation\":null,\"birthYear\":null,\"classLevel\":null,\"classNumber\":null,\"profession\":null,\"islamicStudyYears\":null,\"interests\":null,\"city\":\"Pune\",\"country\":\"India\",\"zip\":\"411001\"},"
            + "{\"id\":3,\"token\":931103,\"name\":\"Rc Person 931103\",\"status\":\"Accepted\",\"registeredOn\":\"2025-04-03\",\"requestedClass\":null,\"email\":\"m931103@example.invalid\",\"mobile\":\"+9100931103\",\"residenceLocation\":null,\"preferredLocation\":null,\"workLocation\":null,\"birthYear\":null,\"classLevel\":null,\"classNumber\":null,\"profession\":null,\"islamicStudyYears\":null,\"interests\":null,\"city\":\"Pune\",\"country\":\"India\",\"zip\":\"411001\"},"
            + "{\"id\":1,\"token\":931101,\"name\":\"Rc Person 931101\",\"status\":\"Pending\",\"registeredOn\":\"2025-04-01\",\"requestedClass\":\"RC-A\",\"email\":\"m931101@example.invalid\",\"mobile\":\"+9100931101\",\"residenceLocation\":null,\"preferredLocation\":null,\"workLocation\":null,\"birthYear\":null,\"classLevel\":null,\"classNumber\":null,\"profession\":null,\"islamicStudyYears\":null,\"interests\":null,\"city\":\"Pune\",\"country\":\"India\",\"zip\":\"411001\"}"
            + "]}"));
        await TestDatabase.ExecuteAsync("update membership.class_registrations set class_level = 'Secondary', interests = 'Teaching,Research' where token = 931101");
        Assert.That(await CellsAsync("/reports/registrations/download?format=xlsx"), Is.EqualTo((string[])
        [
            "Sr. No.|Token|Name|Created On|For Class|Email|Mobile|Location|Birth Year / Age|Profession|Islamic Study|City|Country|Pincode|Status|Level|Interests",
            "1|931104|Rc Person 931104|2025-04-04 10:00:00|m931104@example.invalid|+9100931104|Pune|India|411001|Accepted",
            "2|931103|Rc Person 931103|2025-04-03 10:00:00|m931103@example.invalid|+9100931103|Pune|India|411001|Accepted",
            "3|931101|Rc Person 931101|2025-04-01 10:00:00|RC-A|m931101@example.invalid|+9100931101|Pune|India|411001|Pending|Secondary|Teaching,Research",
        ]));
        Assert.That(await CellsAsync("/reports/registrations/allocated/download?format=xlsx"), Is.EqualTo((string[])
        [
            "Sr. No.|Token|Name|Created On|Gender|Mobile|Email|Age Range|City|State|Country|Zip Code|Registered On|Last Modified On|Residence Location|Work Location|Class Level|Class Number|Professional Expertise|Interests|Allocated Class|Allocated Level|Allocated Teacher Code|Allocated Teacher|Extra Students",
            "1|931102|Rc Person 931102|Male|+9100931102|m931102@example.invalid|Not mentioned|Pune|India|411001|2025-04-02 10:00:00|RC-A|MIQDAD|931007|Rc Teacher|0",
        ]));
    }
}
