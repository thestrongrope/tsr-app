using System.Globalization;
using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Gender reach, the right, the files, and the limits (REGCAT-R5, R6, R11).</summary>
public sealed partial class RegistrationCategoriesTests
{
    private static readonly string[] CategoryRoutes = [NewlyPath, NewlyPath + "/download?format=xlsx", RemovedPath, RemovedPath + "/download?format=xlsx"];

    private sealed record Table(string Title, string Heading, string Disposition, string[] Headers, IReadOnlyList<string[]> Rows)
    {
        public Dictionary<string, string> Row(string token)
        {
            var row = Rows.Single(r => r[1] == token);
            return Headers.Select((h, i) => (h, i)).ToDictionary(c => c.h, c => row[c.i]);
        }
    }

    private async Task<Table> TableAsync(int caller, string path)
    {
        var file = await kit.DownloadAsync(caller, path);
        Assert.That(file.Status, Is.EqualTo(HttpStatusCode.OK), path + " " + file.Text);
        using var book = file.Workbook();
        var sheet = book.Worksheet(1);
        var header = sheet.RowsUsed().First(r => r.Cell(1).GetString() == "Sr. No.");
        var width = header.LastCellUsed()!.Address.ColumnNumber;
        string[] Cells(int row) => [.. Enumerable.Range(1, width).Select(column => sheet.Cell(row, column).GetString())];
        var rows = sheet.RowsUsed().Where(r => r.RowNumber() > header.RowNumber()).Select(r => Cells(r.RowNumber())).ToList();
        var above = sheet.RowsUsed().Where(r => r.RowNumber() < header.RowNumber()).Select(r => r.FirstCellUsed()!.GetString()).ToList();
        return new Table(above[0], above[^1], file.Disposition!, Cells(header.RowNumber()), rows);
    }

    private static async Task SeedBothGendersAsync()
    {
        foreach (var (token, gender, classId) in new[] { (931401, "1", ClassA), (931402, "2", LadiesClass) })
        {
            await PersonAsync(token, gender);
            await EnrolAsync(token, classId, removedAt: "2025-03-05 10:00:00+00", reason: "left");
            await PersonAsync(token + 10, gender);
            await FormAsync(token + 10);
        }
    }

    [Test]
    public async Task Each_route_keeps_the_caller_s_gender_TC_REGCAT_R5_01_AE7()
    {
        await SeedBothGendersAsync();

        foreach (var (caller, asked, shown, hidden) in new[] { (LadiesAdmin, 1, "2", "1"), (GentsAdmin, 2, "1", "2"), (Both, 2, "2", "1"), (Both, 1, "1", "2"), (Coordinator, 1, "1", "2") })
        {
            foreach (var route in CategoryRoutes)
            {
                var path = route + (route.Contains('?', StringComparison.Ordinal) ? "&" : "?") + "gender=" + asked.ToString(CultureInfo.InvariantCulture);
                var own = route.StartsWith(NewlyPath, StringComparison.Ordinal) ? "9314" + "1" : "9314" + "0";
                var text = route.Contains("download", StringComparison.Ordinal)
                    ? string.Join('\n', (await kit.DownloadAsync(caller, path)).Cells())
                    : (await kit.SendAsync(caller, HttpMethod.Get, path)).Body;
                Assert.That(text, Does.Contain(own + shown), $"{caller} {path}");
                Assert.That(text, Does.Not.Contain(own + hidden), $"{caller} {path}");
            }
        }
    }

    [Test]
    public async Task The_page_s_right_decides_and_a_bad_format_is_refused_before_the_sign_in_TC_REGCAT_R6_01()
    {
        foreach (var route in CategoryRoutes)
        {
            Assert.That((await kit.SendUnsignedAsync(HttpMethod.Get, route)).Status, Is.EqualTo(HttpStatusCode.Unauthorized), route);
            var refused = await kit.SendAsync(Plain, HttpMethod.Get, route);
            Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.Forbidden), route);
            foreach (var caller in (int[])[Admin, GentsAdmin, LadiesAdmin, Coordinator])
            {
                Assert.That((await kit.DownloadAsync(caller, route)).Status, Is.EqualTo(HttpStatusCode.OK), route);
            }
        }

        foreach (var route in (string[])[NewlyPath, RemovedPath])
        {
            var bad = await kit.SendUnsignedAsync(HttpMethod.Get, route + "/download?format=csv");
            Assert.That((bad.Status, bad.Detail), Is.EqualTo((HttpStatusCode.UnprocessableEntity, "format must be xlsx or pdf")));
        }
    }

    [Test]
    public async Task The_removed_file_holds_the_screen_s_rows_in_order_and_nobody_is_headers_only_TC_REGCAT_R11_02()
    {
        var empty = await TableAsync(GentsAdmin, RemovedPath + "/download?format=xlsx");
        Assert.That(empty.Rows, Is.Empty);

        await PersonAsync(931421);
        await FormAsync(931421, forClass: ClassB);
        await EnrolAsync(931421, ClassA, "2025-01-01", "2025-03-05 10:00:00+00", "first");
        await EnrolAsync(931421, ClassB, "2025-04-01", "2025-04-02 10:00:00+00", "=HYPERLINK(\"http://evil.invalid\")");
        await PersonAsync(931422);
        await EnrolAsync(931422, ClassA, "2025-01-01", "2025-09-01 10:00:00+00", "later");

        var table = await TableAsync(GentsAdmin, RemovedPath + "/download?format=xlsx");

        Assert.That(table.Title, Is.EqualTo("Removed from a class: Gents"));
        Assert.That(table.Disposition, Does.Match("Registrations-removed-Gents-[0-9]{8}\\.xlsx"));
        Assert.That(table.Headers, Is.EqualTo((string[])
        [
            "Sr. No.", "Token", "Name", "Email", "Mobile", "City", "Country", "Pincode", "Registered On", "For Class", "Residence", "Location", "Work", "Birth Year", "Level", "Class Number", "Profession", "Islamic Study", "Interests",
            "Class Left", "Teacher", "Joined", "Left", "Time In Class", "Reason", "Earlier Classes",
        ]));
        Assert.That(table.Rows.Select(r => r[1]), Is.EqualTo((string[])["931422", "931421"]));
        var row = table.Row("931421");
        Assert.That(row["For Class"], Is.EqualTo("RC-B"));
        Assert.That(row["Class Left"], Is.EqualTo("RC-B"));
        Assert.That(row["Time In Class"], Is.EqualTo("1 day"));
        Assert.That(row["Reason"], Is.EqualTo("=HYPERLINK(\"http://evil.invalid\")"));
        Assert.That(row["Earlier Classes"], Is.EqualTo("RC-A, Rc Teacher, 2025-01-01 to 2025-03-05, 63 days, first"));

        var pdf = await kit.DownloadAsync(GentsAdmin, RemovedPath + "/download?format=pdf");
        Assert.That((pdf.Status, pdf.ContentType), Is.EqualTo((HttpStatusCode.OK, "application/pdf")));
        Assert.That(renderer.Html, Does.Contain("RC-B").And.Contain("931422"));
    }

    /// <summary>People 940001 and up, each a gents member; <paramref name="removed"/> puts them out of class A, else they only filled in the form.</summary>
    private static Task ManyAsync(int count, bool removed) => TestDatabase.ExecuteAsync(
        $"insert into identity.users (token, email) select 940000 + n, 'm' || (940000 + n) || '@example.invalid' from generate_series(1, {count}) n; "
        + "insert into membership.member_profiles (user_id, name, gender) select id, 'Rc Many', '1' from identity.users where token > 940000; "
        + (removed
            ? $"insert into classes.class_students (class_id, token_no, joined_on, status, removed_at, removed_reason) select {ClassA}, token, date '2025-01-01', 'I', timestamptz '2025-02-01', 'left' from identity.users where token > 940000"
            : "insert into membership.class_registrations (token, status) select token, 'Pending' from identity.users where token > 940000"));

    [TestCase(false, NewlyPath, "registrants")]
    [TestCase(true, RemovedPath, "people")]
    public async Task More_than_5000_people_is_said_on_the_screen_and_in_the_file_TC_REGCAT_CAP_01(bool removed, string path, string field)
    {
        await ManyAsync(5001, removed);

        var answer = await kit.SendAsync(GentsAdmin, HttpMethod.Get, path);
        var table = await TableAsync(GentsAdmin, path + "/download?format=xlsx");

        Assert.That(answer.Json!["complete"]!.GetValue<bool>(), Is.False);
        Assert.That(answer.Json![field]!.AsArray(), Has.Count.EqualTo(5000));
        Assert.That(table.Rows, Has.Count.EqualTo(5000));
        Assert.That(table.Heading, Does.EndWith(", the 5000 most recent only"));
    }

    [TestCase(false, NewlyPath)]
    [TestCase(true, RemovedPath)]
    public async Task A_PDF_holds_at_most_1000_people_TC_REGCAT_CAP_02(bool removed, string path)
    {
        await ManyAsync(1001, removed);

        var refused = await kit.DownloadAsync(GentsAdmin, path + "/download?format=pdf");
        Assert.That(refused.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), refused.Text);
        Assert.That(refused.Text, Does.Contain("This list is too long for a PDF. Share it as Excel."));
        Assert.That((await kit.DownloadAsync(GentsAdmin, path + "/download?format=xlsx")).Status, Is.EqualTo(HttpStatusCode.OK));

        await TestDatabase.ExecuteAsync("delete from identity.users where token = 941001");
        var made = await kit.DownloadAsync(GentsAdmin, path + "/download?format=pdf");
        Assert.That(made.Status, Is.EqualTo(HttpStatusCode.OK), made.Text);
    }
}
