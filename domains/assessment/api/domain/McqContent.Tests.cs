using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

/// <summary>A lesson's code and text in one language.</summary>
public sealed class McqContentTests
{
    private static McqContent Content(McqQuestion? question = null) =>
        new("Topic", "Subject", "1", "Name", [question ?? new McqQuestion("Q", "A", "b", null, null, null, null, null)]);

    [TestCase("EN-MK-AQ-AD-01", "MK-AQ-AD-01")]
    [TestCase("ur-MK-AQ-AD-01", "MK-AQ-AD-01")]
    [TestCase("MK-AQ-AD-01", "MK-AQ-AD-01")]
    public void The_tail_of_a_code_has_no_language_letters(string code, string tail)
    {
        Assert.That(McqLanguage.TailOf(code), Is.EqualTo(tail));
    }

    [Test]
    public void The_code_of_a_translation_is_the_tail_with_its_letters()
    {
        Assert.That(McqLanguage.Of("gu")!.CodeOf("MK-AQ-AD-01"), Is.EqualTo("GU-MK-AQ-AD-01"));
        Assert.That(McqLanguage.Of("fr"), Is.Null);
    }

    [Test]
    public void A_topic_and_subject_have_no_space_around_them()
    {
        var cleaned = (Content() with { Topic = " Aqaed ", Subject = "Adl " }).Cleaned();

        Assert.That((cleaned.Topic, cleaned.Subject), Is.EqualTo(("Aqaed", "Adl")));
    }

    [Test]
    public void A_whole_text_has_no_fault()
    {
        Assert.That(Content().Fault(), Is.Null);
    }

    [Test]
    public void A_text_the_tables_in_use_could_not_hold_is_named()
    {
        Assert.That(Content(new McqQuestion("Q", new string('a', 501), null, null, null, null, null, null)).Fault(),
            Is.EqualTo("Question 1: The right answer is longer than 500 characters"));
        Assert.That(Content(new McqQuestion("Q\0", "A", null, null, null, null, null, null)).Fault(),
            Is.EqualTo("Question 1: The question has a character that cannot be saved"));
        Assert.That((Content() with { Topic = " " }).Fault(), Is.EqualTo("The topic is empty"));
    }

    [Test]
    public void A_question_without_its_answer_may_be_saved_but_is_missing_something()
    {
        var half = Content(new McqQuestion("Q", "", null, null, null, null, null, null));

        Assert.That(half.Fault(), Is.Null);
        Assert.That(half.Missing(), Is.EqualTo("Question 1: The right answer is empty"));
    }

    [Test]
    public void An_empty_option_and_no_option_are_the_same_text()
    {
        var blank = Content(new McqQuestion("Q", "A", "b", "", "", "", null, null)).Cleaned();

        Assert.That(blank.SameAs(Content()), Is.True);
        Assert.That(blank.SameAs(Content(new McqQuestion("Q", "A", "c", null, null, null, null, null))), Is.False);
    }
}
