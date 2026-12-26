using System.Text;
using NUnit.Framework;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Tests.Domain;

public sealed class FeedbackRecordTests
{
    private static Result<FeedbackRecording> Read(string json) => FeedbackRecord.Read(JsonBody.Parse(Encoding.UTF8.GetBytes(json)).Value!);

    [TestCase("", false)]
    [TestCase(""","operational":null""", false)]
    [TestCase(""","operational":false""", false)]
    [TestCase(""","operational":true""", true)]
    public void A_whole_body_is_read_and_operational_may_be_left_out(string more, bool operational)
    {
        var read = Read("""{"clientId":"rec-1","memberToken":900001,"text":"  a calendar  " """ + more + "}").Value!;

        Assert.That((read.ClientId.Value, read.MemberToken, read.Text.Value, read.Operational), Is.EqualTo(("rec-1", 900001L, "a calendar", operational)));
    }

    // TC-FEEDBACK-R49-01
    [TestCase("""{"memberToken":1,"text":"a"}""", "clientId is required")]
    [TestCase("""{"clientId":5,"memberToken":1,"text":"a"}""", "clientId is required")]
    [TestCase("""{"clientId":"c","text":"a"}""", "memberToken must be a member number")]
    [TestCase("""{"clientId":"c","memberToken":"1","text":"a"}""", "memberToken must be a member number")]
    [TestCase("""{"clientId":"c","memberToken":0,"text":"a"}""", "memberToken must be a member number")]
    [TestCase("""{"clientId":"c","memberToken":1.5,"text":"a"}""", "memberToken must be a member number")]
    [TestCase("""{"clientId":"c","memberToken":1}""", "text is required")]
    [TestCase("""{"clientId":"c","memberToken":1,"text":" \n "}""", "text is required")]
    [TestCase("""{"clientId":"c","memberToken":1,"text":[]}""", "text must be text")]
    [TestCase("""{"clientId":"c","memberToken":1,"text":"a\u0000b"}""", "text must be text")]
    [TestCase("""{"clientId":"c","memberToken":1,"text":"a","operational":1}""", "operational must be true or false")]
    public void A_malformed_field_is_refused(string json, string error) => Assert.That(Read(json).Error, Is.EqualTo(error));

    // TC-FEEDBACK-R51-01
    [Test]
    public void The_message_quotes_the_request_whole_in_the_inbox_and_its_start_in_the_push()
    {
        var notice = FeedbackRecord.NoticeOf(7, 900001, "first line\n" + new string('x', 100));

        Assert.That(notice.Title, Is.EqualTo("Your request to TSR"));
        Assert.That(notice.InboxBody, Is.EqualTo("We have recorded your request from WhatsApp: \"first line\n" + new string('x', 100) + "\". You can follow it in the app under My feedback."));
        Assert.That(notice.PushBody, Is.EqualTo("We have recorded your request from WhatsApp: \"first line " + new string('x', 69) + "…\". You can follow it in the app under My feedback."));
    }

    // Both messages about one item are delivered, and an account deletion finds both by the item's prefix.
    [Test]
    public void The_two_messages_about_one_item_have_different_keys_with_one_prefix()
    {
        Assert.That(FeedbackRecord.NoticeOf(7, 900001, "a").DedupeKey, Is.EqualTo("feedback-handled:7:recorded"));
        Assert.That(FeedbackReply.NoticeOf(7, 900001, "a", null).DedupeKey, Is.EqualTo("feedback-handled:7"));
    }
}
