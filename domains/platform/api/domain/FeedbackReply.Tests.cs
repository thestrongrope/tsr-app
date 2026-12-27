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

    // Read whether or not the sender is told: the version is part of the mark.
    [TestCase("""{"releasedVersion":"2.0.4"}""", "2.0.4")]
    [TestCase("""{"tellSender":false,"releasedVersion":" 2.0.4 "}""", "2.0.4")]
    [TestCase("""{"tellSender":true,"releasedVersion":"9999.9999.9999"}""", "9999.9999.9999")]
    [TestCase("""{"releasedVersion":"  "}""", null)]
    [TestCase("""{"releasedVersion":null}""", null)]
    [TestCase("""{"tellSender":true}""", null)]
    public void The_version_is_trimmed_and_a_blank_one_is_none(string json, string? version) =>
        Assert.That(Read(json).Value!.ReleasedVersion, Is.EqualTo(version));

    [TestCase("\"2\"")]
    [TestCase("\"2.0\"")]
    [TestCase("\"2.0.4.1\"")]
    [TestCase("\"2.0.4+10\"")]
    [TestCase("\"v2.0.4\"")]
    [TestCase("\"2 .0.4\"")]
    [TestCase("\"12345.0.0\"")]
    [TestCase("\"2.0.\\u0664\"")]
    [TestCase("2")]
    public void Anything_else_is_not_a_version(string value) =>
        Assert.That(Read($$"""{"releasedVersion":{{value}}}""").Error, Is.EqualTo("releasedVersion must be a version like 2.0.4"));

    [Test]
    public void The_message_names_the_version_before_the_note()
    {
        var noted = FeedbackReply.NoticeOf(7, 900001, "Calendar", "It is in the app", "2.0.4");
        var plain = FeedbackReply.NoticeOf(7, 900001, "Calendar", null, "2.0.4");

        Assert.That(noted.InboxBody, Is.EqualTo("Thank you for your feedback: \"Calendar\". Released in version 2.0.4. It is in the app"));
        Assert.That(plain.PushBody, Is.EqualTo("Thank you for your feedback: \"Calendar\". Released in version 2.0.4. The TSR team has looked at it."));
    }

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
