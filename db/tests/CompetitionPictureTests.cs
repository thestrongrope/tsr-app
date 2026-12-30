using System.Net;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>
/// The pictures of a quiz of our own, its banner and its winners frame (/admin/competitions/{id}/pictures/{slot} and the public /competitions/{id}/pictures/{slot}/{key}) against a real database through the API as the limited role
/// (capabilities/quiz-competition.md). World: 923001 holds quiz:admin (a named grant), 923004 holds nothing.
/// </summary>
[TestFixture]
public sealed class CompetitionPictureTests
{
    private const int Admin = 923001;
    private const int Nobody = 923004;
    private const string Route = "/admin/competitions";
    private const int TwoMegabytes = 2 * 1024 * 1024;

    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task StartAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync("truncate access.user_permissions, platform.outbox, assessment.quiz_state, assessment.competitions restart identity cascade");
        kit = new MembershipTestKit();
        foreach (var token in new[] { Admin, Nobody })
        {
            await MembershipTestKit.AddMemberAsync(token, "Quiz " + token, "1");
        }

        await TestDatabase.ExecuteAsync("insert into access.user_permissions (user_id, permission) select id, 'quiz:admin:all' from identity.users where token = 923001");
        await TestDatabase.ExecuteAsync("update membership.member_profiles set country = 'India'");
    }

    [TearDown]
    public void Stop() => kit.Dispose();

    /// <summary>A PNG header of 1600 by 400 padded to <paramref name="length"/> bytes; <paramref name="mark"/> tells two apart.</summary>
    private static byte[] Png(int length = 64, byte mark = 0)
    {
        byte[] header = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 0x06, 0x40, 0, 0, 0x01, 0x90];
        var bytes = new byte[length];
        header.CopyTo(bytes, 0);
        bytes[^1] = mark;
        return bytes;
    }

    private static byte[] Jpeg() => [0xFF, 0xD8, 0xFF, 0xC0, 0, 11, 8, 0x01, 0x90, 0x06, 0x40, 1, 1, 0x11, 0, 0xFF, 0xD9];

    private async Task<JsonNode> Ok(HttpMethod method, string path, JsonNode? body = null)
    {
        var reply = await kit.SendAsync(Admin, method, path, body?.ToJsonString());
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Body);
        return reply.Json!;
    }

    private async Task<int> Create() => (await Ok(HttpMethod.Post, Route, new JsonObject { ["kind"] = "grand" }))["id"]!.GetValue<int>();

    private Task<MembershipTestKit.BytesReply> Upload(int id, byte[] bytes, int? caller = Admin) =>
        kit.SendBytesAsync(caller, HttpMethod.Put, $"{Route}/{id}/pictures/banner", bytes);

    private async Task<string> Uploaded(int id, byte[] bytes)
    {
        var reply = await Upload(id, bytes);
        Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), reply.Text);
        return JsonNode.Parse(reply.Text)!["url"]!.GetValue<string>();
    }

    private Task<MembershipTestKit.BytesReply> Picture(string address) => kit.SendBytesAsync(null, HttpMethod.Get, address);

    private async Task<string?> Address(string path) => (await Ok(HttpMethod.Get, path))["banner_url"]?.GetValue<string>();

    [Test]
    public async Task An_uploaded_picture_is_on_every_read_of_the_quiz_and_served_to_anyone_with_its_type_for_a_year()
    {
        var id = await Create();
        var read = await Ok(HttpMethod.Get, $"{Route}/{id}");
        Assert.That(((JsonObject)read).ContainsKey("banner_url") && read["banner_url"] is null, Is.True, "null without a banner");
        var picture = Png(1000, 7);

        var address = await Uploaded(id, picture);

        Assert.That(address, Does.Match($"^/competitions/{id}/pictures/banner/[0-9a-f]{{32}}$"));
        foreach (var path in new[] { $"{Route}/{id}", $"/competitions/{id}/episodes/1", $"/competitions/{id}/rules" })
        {
            Assert.That(await Address(path), Is.EqualTo(address), path);
        }

        var served = await Picture(address);
        Assert.That((served.Status, served.ContentType, served.NoSniff, served.CacheControl), Is.EqualTo((HttpStatusCode.OK, "image/png", "nosniff", "public, max-age=31536000, immutable")));
        Assert.That(served.Bytes, Is.EqualTo(picture));
        Assert.That((await Picture(await Uploaded(id, Jpeg()))).ContentType, Is.EqualTo("image/jpeg"));
    }

    [Test]
    public async Task A_new_picture_has_a_new_address_and_a_removed_or_wrong_address_is_404()
    {
        var id = await Create();
        var first = await Uploaded(id, Png(mark: 1));

        var second = await Uploaded(id, Png(mark: 2));

        Assert.That(second, Is.Not.EqualTo(first));
        Assert.That((await Picture(first)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Picture(second)).Bytes, Is.EqualTo(Png(mark: 2)));
        Assert.That((await Picture($"/competitions/{await Create()}/pictures/banner/{second[(second.LastIndexOf('/') + 1)..]}")).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await Picture($"/competitions/x/pictures/banner/{second[(second.LastIndexOf('/') + 1)..]}")).Status, Is.EqualTo(HttpStatusCode.NotFound));

        var removed = await kit.SendBytesAsync(Admin, HttpMethod.Delete, $"{Route}/{id}/pictures/banner");

        Assert.That((removed.Status, removed.Text), Is.EqualTo((HttpStatusCode.OK, """{"url":null}""")));
        Assert.That((await Picture(second)).Status, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Address($"{Route}/{id}"), Is.Null);
        Assert.That(await Address($"/competitions/{id}/episodes/1"), Is.Null);
    }

    [Test]
    public async Task The_winners_frame_is_a_picture_of_its_own_beside_the_banner_with_its_own_refusals()
    {
        var id = await Create();
        var banner = await Uploaded(id, Png(mark: 1));

        var frame = await kit.SendBytesAsync(Admin, HttpMethod.Put, $"{Route}/{id}/pictures/frame", Png(mark: 2));

        Assert.That(frame.Status, Is.EqualTo(HttpStatusCode.OK), frame.Text);
        var address = JsonNode.Parse(frame.Text)!["url"]!.GetValue<string>();
        Assert.That(address, Does.Match($"^/competitions/{id}/pictures/frame/[0-9a-f]{{32}}$"));
        var read = await Ok(HttpMethod.Get, $"{Route}/{id}");
        Assert.That((read["banner_url"]!.GetValue<string>(), read["winners_frame_url"]!.GetValue<string>()), Is.EqualTo((banner, address)));
        Assert.That((await Picture(address)).Bytes, Is.EqualTo(Png(mark: 2)));
        Assert.That((await Picture(address.Replace("/frame/", "/banner/", StringComparison.Ordinal))).Status, Is.EqualTo(HttpStatusCode.NotFound), "a key is its slot's");

        var large = await kit.SendBytesAsync(Admin, HttpMethod.Put, $"{Route}/{id}/pictures/frame", Png(TwoMegabytes + 1));
        var other = await kit.SendBytesAsync(Admin, HttpMethod.Put, $"{Route}/{id}/pictures/frame", "not a picture"u8.ToArray());
        Assert.That(large.Text, Is.EqualTo("""{"detail":"The winners frame must be 2 MB or smaller."}"""));
        Assert.That(other.Text, Is.EqualTo("""{"detail":"The winners frame must be a JPG or PNG picture."}"""));
        Assert.That((await kit.SendBytesAsync(Admin, HttpMethod.Put, $"{Route}/{id}/pictures/poster", Png())).Status, Is.EqualTo(HttpStatusCode.NotFound));

        await kit.SendBytesAsync(Admin, HttpMethod.Delete, $"{Route}/{id}/pictures/frame");
        read = await Ok(HttpMethod.Get, $"{Route}/{id}");
        Assert.That((read["banner_url"]!.GetValue<string>(), read["winners_frame_url"]), Is.EqualTo((banner, (JsonNode?)null)));
    }

    [Test]
    public async Task A_change_of_banner_leaves_the_quizs_version_so_unsaved_settings_still_save()
    {
        var id = await Create();

        await Uploaded(id, Png());

        Assert.That((await Ok(HttpMethod.Get, $"{Route}/{id}"))["version"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public async Task A_file_over_2_MB_and_a_file_that_is_no_picture_are_refused_and_nothing_changes()
    {
        var id = await Create();
        var address = await Uploaded(id, Png(TwoMegabytes));

        var large = await Upload(id, Png(TwoMegabytes + 1));
        var other = await Upload(id, "not a picture"u8.ToArray());

        Assert.That((large.Status, large.Text), Is.EqualTo((HttpStatusCode.RequestEntityTooLarge, """{"detail":"The banner must be 2 MB or smaller."}""")));
        Assert.That((other.Status, other.Text), Is.EqualTo((HttpStatusCode.UnprocessableEntity, """{"detail":"The banner must be a JPG or PNG picture."}""")));
        Assert.That(await Address($"{Route}/{id}"), Is.EqualTo(address));
        Assert.That((await Upload(999, Png())).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Upload_and_remove_need_quiz_admin_and_the_body_of_anyone_else_is_not_looked_at()
    {
        var id = await Create();
        var tooLarge = Png(TwoMegabytes + 1);

        Assert.That((await Upload(id, tooLarge, Nobody)).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await Upload(id, tooLarge, null)).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That((await kit.SendBytesAsync(Nobody, HttpMethod.Delete, $"{Route}/{id}/pictures/banner")).Status, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await kit.SendBytesAsync(null, HttpMethod.Delete, $"{Route}/{id}/pictures/banner")).Status, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task A_copy_takes_the_banner_along_at_an_address_of_its_own()
    {
        var id = await Create();
        var address = await Uploaded(id, Png(mark: 3));

        var copy = await Ok(HttpMethod.Post, $"{Route}/{id}/copy", new JsonObject());

        var copied = copy["banner_url"]!.GetValue<string>();
        Assert.That(copied, Does.StartWith($"/competitions/{copy["id"]!.GetValue<int>()}/pictures/banner/"));
        Assert.That((await Picture(copied)).Bytes, Is.EqualTo(Png(mark: 3)));
        await Uploaded(id, Png(mark: 4));
        Assert.That((await Picture(copied)).Bytes, Is.EqualTo(Png(mark: 3)), "the copy's picture is its own");
        Assert.That((await Picture(address)).Status, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Reading_a_quiz_never_reads_the_pictures_bytes()
    {
        var id = await Create();
        var address = await Uploaded(id, Png());
        // The API's role may read every column but the picture: a read that asks for it fails.
        await TestDatabase.ExecuteAsync(
            "revoke select on assessment.competition_pictures from tsr_app; grant select (competition_id, slot, key, content_type, changed_at, changed_by) on assessment.competition_pictures to tsr_app");
        try
        {
            foreach (var path in new[] { $"{Route}/{id}", $"/competitions/{id}/episodes/1", $"/competitions/{id}/rules", Route, "/quiz/info" })
            {
                await Ok(HttpMethod.Get, path);
            }

            Assert.That((await Picture(address)).Status, Is.EqualTo(HttpStatusCode.InternalServerError), "the revoke is in force");
        }
        finally
        {
            await TestDatabase.ExecuteAsync("grant select on assessment.competition_pictures to tsr_app");
        }
    }
}
