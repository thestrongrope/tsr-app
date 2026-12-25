using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The conduction list's period and filter (issue 402): <c>from</c> and <c>to</c> narrow the list and the counts, <c>conducted</c> narrows the list and its pages only.
/// The class has 25 sessions, one a day from 2026-01-01; those of the 1st, 2nd and 3rd of January and the 25th were not held.
/// </summary>
public sealed class ConductionListFilterTests
{
    private const int Teacher = 904302;
    private const int Class = 9861;
    private const string Path = "/classes/9861/conduction";

    private static readonly string[] DefaultFields = ["class", "sessions", "totalRecords", "totalPages", "page", "conductedRecords"];

    private MembershipTestKit kit = null!;

    [OneTimeSetUp]
    public void Start() => kit = new MembershipTestKit();

    [OneTimeTearDown]
    public void Stop() => kit.Dispose();

    [SetUp]
    public async Task SeedAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate platform.outbox, classes.class_attendance, classes.class_sessions, classes.class_students, classes.class_schedules, classes.classes restart identity cascade");
        await MembershipTestKit.AddMemberAsync(Teacher, "Cl Teacher", "1");
        await TestDatabase.ExecuteAsync(
            "insert into platform.genders (id, name) values (1, 'Male'), (2, 'Female') on conflict do nothing; "
            + "insert into classes.class_levels (id, code, name, sort_order) values (3, 'MK', 'MIQDAD', 3) on conflict do nothing; "
            + "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, created_by) values "
            + $"({Class}, 'CL-1', 1, 'cllnk1', 'Cl Class', 3, {Teacher}, 1, 'Offline', 'A', {Teacher}); "
            + "insert into classes.class_sessions (class_id, teacher, conducted_on, conducted, non_conduction_reason, created_by) "
            + $"select {Class}, {Teacher}, date '2026-01-01' + n - 1, case when n <= 3 or n = 25 then 0 else 1 end, case when n <= 3 or n = 25 then 'Rain' end, {Teacher} from generate_series(1, 25) as n");
    }

    private async Task<MembershipTestKit.Reply> GetAsync(string query)
    {
        return await kit.SendAsync(Teacher, HttpMethod.Get, Path + query);
    }

    private async Task AssertListAsync(string query, int total, int conducted, int pages, params string[] days)
    {
        var reply = await GetAsync(query);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        Assert.That((int)reply.Json!["totalRecords"]!, Is.EqualTo(total), "totalRecords");
        Assert.That((int)reply.Json!["conductedRecords"]!, Is.EqualTo(conducted), "conductedRecords");
        Assert.That((double)reply.Json!["totalPages"]!, Is.EqualTo(pages), "totalPages");
        Assert.That(reply.Json!["sessions"]!.AsArray().Select(s => (string)s!["conductedOn"]!), Is.EqualTo(days));
    }

    private static string[] January(int newest, int oldest) => [.. Enumerable.Range(oldest, newest - oldest + 1).Reverse().Select(d => $"2026-01-{d:00}")];

    [Test]
    public async Task Without_parameters_the_answer_is_as_before()
    {
        await AssertListAsync(string.Empty, 25, 21, 2, January(25, 6));
        var reply = await GetAsync(string.Empty);

        Assert.That(reply.Json!.AsObject().Select(p => p.Key), Is.EqualTo(DefaultFields));
    }

    [Test]
    public async Task A_period_narrows_the_list_and_the_counts_with_both_ends_included()
    {
        await AssertListAsync("?from=2026-01-03&to=2026-01-05", 3, 2, 1, January(5, 3));
        await AssertListAsync("?from=2026-01-24", 2, 1, 1, January(25, 24));
        await AssertListAsync("?to=2026-01-02", 2, 0, 1, January(2, 1));
        await AssertListAsync("?from=2027-01-01&to=2027-01-31", 0, 0, 0);
    }

    [Test]
    public async Task The_filter_narrows_the_list_and_its_pages_but_not_the_counts()
    {
        await AssertListAsync("?conducted=0", 25, 21, 1, "2026-01-25", "2026-01-03", "2026-01-02", "2026-01-01");
        await AssertListAsync("?conducted=0&pageSize=3&page=2", 25, 21, 2, "2026-01-01");
        await AssertListAsync("?conducted=1", 25, 21, 2, January(24, 5));
        await AssertListAsync("?conducted=1&page=2", 25, 21, 2, "2026-01-04");
        await AssertListAsync("?conducted=0&from=2026-01-02&to=2026-01-10", 9, 7, 1, January(3, 2));

        var reply = await GetAsync("?conducted=0&from=2026-01-02");
        Assert.That((int)reply.Json!["listedRecords"]!, Is.EqualTo(3));
        Assert.That((int)(await GetAsync("?conducted=1")).Json!["listedRecords"]!, Is.EqualTo(21));
    }

    [TestCase("?from=2026-02-30", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("?to=yesterday", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("?from=", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("?from=2026-01-05&to=2026-01-04", "from and to must be dates as YYYY-MM-DD, from not after to")]
    [TestCase("?conducted=2", "conducted must be 1 or 0")]
    [TestCase("?conducted=abc", "conducted must be 1 or 0")]
    [TestCase("?conducted=", "conducted must be 1 or 0")]
    public async Task A_bad_period_or_filter_is_refused(string query, string detail)
    {
        var reply = await GetAsync(query);

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.UnprocessableEntity), reply.Body);
        Assert.That((string?)reply.Json!["detail"], Is.EqualTo(detail));
    }
}
