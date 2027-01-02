using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

/// <summary>What a translation must keep of its English text before it is put in use (MCQT-R1, R3).</summary>
public sealed class McqCheckTests
{
    private const string Verse = "إِنَّا أَعْطَيْنَاكَ";

    private static McqQuestion Question(string question = "Q", string? option2 = null, string? reason1 = null, string answer = "A") =>
        new McqQuestion(question, answer, "b", option2, null, reason1, null, null).Cleaned();

    private static McqContent Text(params McqQuestion[] questions) => new("t", "s", "l", "n", questions);

    private static string Faults(McqContent english, McqContent translation) => string.Join(" | ", McqCheck.Faults(english, translation));

    [Test]
    public void TC_MCQT_R1_01_The_same_questions_and_the_same_fields_pass()
    {
        Assert.That(Faults(Text(Question(option2: "c", reason1: "w")), Text(Question("પ્ર", option2: "ગ", reason1: "કારણ"))), Is.Empty);
    }

    [Test]
    public void TC_MCQT_R1_01_A_question_less_or_more_is_named()
    {
        Assert.That(Faults(Text(Question(), Question()), Text(Question())), Is.EqualTo("Question 2 of the English is missing."));
        Assert.That(Faults(Text(Question()), Text(Question(), Question())), Is.EqualTo("Question 2 is not in the English."));
    }

    [Test]
    public void TC_MCQT_R1_01_An_other_answer_or_reason_less_or_more_is_named()
    {
        Assert.That(
            Faults(Text(Question(option2: "c", reason1: "w")), Text(Question())),
            Is.EqualTo("Question 1: the second other answer is filled in the English and empty here. | Question 1: the reason of the first other answer is filled in the English and empty here."));
        Assert.That(Faults(Text(Question()), Text(Question(option2: "c"))), Is.EqualTo("Question 1: the second other answer is empty in the English and filled here."));
    }

    [Test]
    public void TC_MCQT_R3_01_The_Arabic_stands_letter_for_letter_and_mark_for_mark()
    {
        var english = Text(Question($"What does {Verse} mean?"));
        const string Fault = "Question 1: the Arabic of the question is not as in the English.";

        Assert.That(Faults(english, Text(Question("શું? " + Verse.Replace(" ", "  \n ") + " ."))), Is.Empty);
        Assert.That(Faults(english, Text(Question("શું?"))), Is.EqualTo(Fault));
        Assert.That(Faults(english, Text(Question(Verse[..^1]))), Is.EqualTo(Fault), "a mark less");
        Assert.That(Faults(english, Text(Question(Verse + "ُ"))), Is.EqualTo(Fault), "a mark more");
        Assert.That(Faults(english, Text(Question(Verse.Replace('ك', 'ق')))), Is.EqualTo(Fault), "another letter");
        Assert.That(Faults(english, Text(Question("શું?", answer: Verse))), Is.EqualTo(Fault), "in another field");
    }

    [Test]
    public void TC_MCQT_R3_01_Arabic_that_a_translation_adds_and_Arabic_outside_the_questions_are_accepted()
    {
        var english = new McqContent("t", "s", "قال", "قال", [Question()]);

        Assert.That(Faults(english, Text(Question("عليه السلام"))), Is.Empty);
        Assert.That(Faults(Text(Question("بِسْمِ، then")), Text(Question("بِسْمِ اللَّهِ"))), Is.Empty, "punctuation ends a passage");
    }
}
