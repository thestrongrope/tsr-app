using System.Net;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// Cut-over check 3: a list PHP sorts by a name comes in MariaDB's order (utf8mb4_unicode_520_ci): case and accents are ignored,
/// a space sorts before a letter, and a trailing space is ignored. PostgreSQL's default order differs on each of the three, so
/// the queries sort by <c>rtrim(x::text) collate "geo_ci_ai" nulls first</c>. Synthetic people 9164xx (see <see cref="LinkKit"/>).
/// </summary>
public sealed class NameOrderTests
{
    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task SeedAsync()
    {
        await LinkKit.SeedAsync();
        kit = new MembershipTestKit();
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    [Test]
    public async Task The_class_roster_is_in_the_order_MariaDB_gave()
    {
        // Token order is the reverse of the expected order, so a sort by token cannot pass by accident.
        (int Token, string Name)[] expected =
        [
            (916459, "Ali Raza"),   // a space sorts before a letter: "Ali Raza" before "Alia"
            (916458, "alia "),      // lower case, and the trailing space is ignored: before "Alib"
            (916457, "Alib"),
            (916456, "Ålic"),       // an accent is ignored: among the plain names
            (916455, "ALID"),
        ];
        foreach (var (token, name) in expected)
        {
            await LinkKit.AddMemberAsync(token, name, "Male");
            await LinkKit.EnrolAsync(LinkKit.ClassA, token);
        }

        var reply = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, $"/classes/{LinkKit.ClassA}/manage");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var tokens = reply.Json!["students"]!.AsArray().Select(s => s!["token"]!.GetValue<int>()).ToList();
        Assert.That(tokens, Is.EqualTo(expected.Select(e => e.Token).ToList()));
    }

    // Class codes, in the order MariaDB gives: a hyphen before a digit, an accent and case ignored. The ids are the reverse of
    // that order and the default order puts the accented code last, so neither a sort by id nor the default order can pass.
    private static readonly (int Id, string Code)[] CodesInMariaDbOrder =
    [
        (916419, "AB-9"),
        (916418, "ab1"),
        (916417, "\u00c4b2"),
        (916416, "AC1"),
    ];

    private static async Task AddClassesAsync(int token)
    {
        foreach (var (id, code) in CodesInMariaDbOrder)
        {
            await LinkKit.AddClassAsync(id, code, 1);
            await LinkKit.EnrolAsync(id, token);
        }
    }

    [Test]
    public async Task The_classes_of_a_member_card_are_in_MariaDB_code_order()
    {
        await AddClassesAsync(LinkKit.Member);

        var reply = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, $"/admin/members/{LinkKit.Member}");

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var ids = reply.Json!["classesNow"]!.AsArray().Select(c => c!["id"]!.GetValue<int>()).ToList();
        Assert.That(ids, Is.EqualTo(CodesInMariaDbOrder.Select(c => c.Id).ToList()));
    }

    [Test]
    public async Task The_classes_of_an_extra_student_in_the_link_preview_are_in_MariaDB_code_order()
    {
        await AddClassesAsync(LinkKit.Extra);

        var reply = await kit.SendAsync(LinkKit.Admin, HttpMethod.Get, LinkKit.Path(LinkKit.Extra, LinkKit.Member));

        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        var ids = reply.Json!["extra"]!["classes"]!.AsArray().Select(c => c!["id"]!.GetValue<int>()).ToList();
        Assert.That(ids, Is.EqualTo(CodesInMariaDbOrder.Select(c => c.Id).ToList()));
    }
}
