using System.Text;
using NUnit.Framework;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Tests.Domain;

public sealed class FeedbackReplyTests
{
    private static Result<FeedbackAsk> Read(string json) => FeedbackReply.Read(JsonBody.Parse(Encoding.UTF8.GetBytes(json)).Value!);

    [TestCase("")]
    [TestCase("{}")]
    [TestCase("""{"tellSender":null}""")]
    [TestCase("""{"tellSender":false,"note":"unused"}""")]
    public void Not_asking_tells_nobody_and_keeps_no_note(string json) =>
        Assert.That(Read(json).Value, Is.EqualTo(new FeedbackAsk(false, null)));

    [TestCase("""{"tellSender":true}""", null)]
    [TestCase("""{"tellSender":true,"note":null}""", null)]
    [TestCase("""{"tellSender":true,"note":"  \n "}""", null)]
    [TestCase("""{"tellSender":true,"note":"  shukran "}""", "shukran")]
    public void The_note_is_trimmed_and_a_blank_one_is_none(string json, string? note) =>
        Assert.That(Read(json).Value, Is.EqualTo(new FeedbackAsk(true, note)));

    // Arabic letters with marks and emoji: each code point counts once, as PHP's mb_strlen does.
    [TestCase("\u0628\u0650", 250)]
    [TestCase("\U0001F600", 500)]
    public void A_note_may_have_500_code_points_and_no_more(string unit, int times)
    {
        var full = string.Concat(Enumerable.Repeat(unit, times));

        Assert.That(Read($$"""{"tellSender":true,"note":"{{full}}"}""").Value!.Note, Is.EqualTo(full));
        Assert.That(Read($$"""{"tellSender":true,"note":"{{full}}x"}""").Error, Is.EqualTo("note must be at most 500 characters"));
    }

    [TestCase("""{"tellSender":1}""", "tellSender must be true or false")]
    [TestCase("""{"tellSender":true,"note":[]}""", "note must be text")]
    [TestCase("""{"tellSender":true,"note":"\u0000"}""", "note must be text")]
    public void Another_type_is_refused(string json, string error) => Assert.That(Read(json).Error, Is.EqualTo(error));

    [Test]
    public void The_message_has_the_note_or_says_the_team_looked_at_it()
    {
        var noted = FeedbackReply.NoticeOf(7, 900001, "I would like a calendar", "It is in version 2.0.3.");
        var plain = FeedbackReply.NoticeOf(7, 900001, "I would like a calendar", null);

        Assert.That(noted.Title, Is.EqualTo("Your feedback to TSR"));
        Assert.That(noted.InboxBody, Is.EqualTo("Thank you for your feedback: \"I would like a calendar\". It is in version 2.0.3."));
        Assert.That(plain.InboxBody, Is.EqualTo("Thank you for your feedback: \"I would like a calendar\". The TSR team has looked at it."));
        Assert.That(plain.PushBody, Is.EqualTo(plain.InboxBody));
    }

    [Test]
    public void The_start_is_one_line_of_at_most_80_characters_and_never_splits_an_emoji()
    {
        var emoji = string.Concat(Enumerable.Repeat("\U0001F600", 81));

        Assert.That(FeedbackReply.StartOf("a\n\n b\tc"), Is.EqualTo("a b c"));
        Assert.That(FeedbackReply.StartOf(new string('a', 80)), Is.EqualTo(new string('a', 80)));
        Assert.That(FeedbackReply.StartOf(new string('a', 81)), Is.EqualTo(new string('a', 80) + "…"));
        Assert.That(FeedbackReply.StartOf(emoji), Is.EqualTo(string.Concat(Enumerable.Repeat("\U0001F600", 80)) + "…"));
        Assert.That(FeedbackReply.StartOf(new string('a', 79) + " more"), Is.EqualTo(new string('a', 79) + "…"));
    }

    [Test]
    public void The_inbox_keeps_the_whole_text_and_the_push_only_the_start()
    {
        var text = "first line\n" + new string('b', 100);

        var notice = FeedbackReply.NoticeOf(7, 900001, text, null);

        Assert.That(notice.InboxBody, Does.Contain(text));
        Assert.That(notice.PushBody, Does.Contain("\"first line " + new string('b', 69) + "…\"."));
    }
}
