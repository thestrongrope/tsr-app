using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

public sealed class CompetitionPlayTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 2, 15, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddMinutes(90);

    private static readonly IReadOnlyList<CompetitionQuestion> Questions =
        [new("One?", ["a", "b"], 1, 11), new("Two?", ["a", "b", "c"], 3, 12)];

    [TestCase(-1, "upcoming")]
    [TestCase(0, "open")]
    [TestCase(89, "open")]
    [TestCase(90, "closed")]
    public void The_phase_follows_from_the_time(int minutes, string phase) =>
        Assert.That(CompetitionPlay.Phase(Start, End, 2, Start.AddMinutes(minutes)), Is.EqualTo(phase));

    [Test]
    public void Without_a_start_or_an_end_nothing_is_open()
    {
        Assert.That(CompetitionPlay.Phase(null, End, 2, Start), Is.EqualTo("upcoming"));
        Assert.That(CompetitionPlay.Phase(Start, null, 2, Start), Is.EqualTo("upcoming"));
    }

    [TestCase(" atlantis ", true)]
    [TestCase("ATLANTIS", true)]
    [TestCase("Atlantis City", false)]
    [TestCase(null, false)]
    public void A_country_is_compared_trimmed_and_without_case(string? country, bool excluded) =>
        Assert.That(CompetitionPlay.IsExcluded(["Atlantis", "Lemuria"], country), Is.EqualTo(excluded));

    [Test]
    public void An_unanswered_question_is_wrong_and_an_unknown_one_is_ignored()
    {
        var choices = CompetitionPlay.Choices([new(12, 3), new(999, 9)], Questions);

        Assert.That(choices.Value, Is.EqualTo(new Dictionary<int, int> { [12] = 3 }));
        Assert.That(CompetitionPlay.Correct(choices.Value!, Questions), Is.EqualTo(1));
    }

    [TestCase(11, 0)]
    [TestCase(11, 3)]
    public void An_option_that_does_not_exist_is_refused(int question, int option) =>
        Assert.That(CompetitionPlay.Choices([new(question, option)], Questions).IsSuccess, Is.False);

    [Test]
    public void An_answer_list_that_is_missing_or_answers_a_question_twice_is_refused()
    {
        Assert.That(CompetitionPlay.Choices(null, Questions).IsSuccess, Is.False);
        Assert.That(CompetitionPlay.Choices([new(11, 1), new(11, 2)], Questions).IsSuccess, Is.False);
        Assert.That(CompetitionPlay.Choices([null], Questions).IsSuccess, Is.False);
    }

    [TestCase(100, 3, 3)]
    [TestCase(60, 3, 2)]
    [TestCase(50, 7, 4)]
    [TestCase(1, 7, 1)]
    public void The_pass_count_is_the_percent_rounded_up(int percent, int questions, int needed)
    {
        Assert.That(CompetitionPlay.PassCount(questions, percent), Is.EqualTo(needed));
        Assert.That(CompetitionPlay.Passes(needed, questions, percent), Is.True);
        Assert.That(CompetitionPlay.Passes(needed - 1, questions, percent), Is.False);
    }

    [Test]
    public void A_started_episode_without_questions_is_not_ready_and_closed_entries_close_everything()
    {
        Assert.That(CompetitionPlay.Phase(Start, End, 0, Start), Is.EqualTo("not_ready"));
        Assert.That(CompetitionPlay.Phase(Start, End, 0, Start.AddMinutes(-1)), Is.EqualTo("upcoming"));
        Assert.That(CompetitionPlay.Phase(Start, End, 2, Start, entriesClosed: true), Is.EqualTo("closed"));
        Assert.That(CompetitionPlay.Phase(Start, End, 2, Start.AddDays(-1), entriesClosed: true), Is.EqualTo("closed"));
    }
}
