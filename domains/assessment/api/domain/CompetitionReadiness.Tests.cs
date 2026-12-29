using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

/// <summary>What a quiz still lacks: TC-G2-01 and TC-M3-01.</summary>
public sealed class CompetitionReadinessTests
{
    private static readonly DateTimeOffset At = new(2027, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private static Competition Full(string kind) => Competition.New(kind) with { RegistrationAt = At, EndsAt = At.AddDays(9), Prizes = [new Prize("First", 1)] };

    private static CompetitionEpisode Episode(int number, int questions = 1) => new(number, number, At.AddDays(number), questions);

    private static IReadOnlyList<string> Missing(Competition quiz, params CompetitionEpisode[] episodes) => CompetitionReadiness.Missing(quiz, episodes);

    [Test]
    public void A_complete_grand_quiz_lacks_nothing() => Assert.That(Missing(Full(Competition.Grand), Episode(1)), Is.Empty);

    [Test]
    public void A_grand_quiz_names_each_thing_it_lacks()
    {
        var quiz = Full(Competition.Grand);

        Assert.That(Missing(quiz with { RegistrationAt = null }, Episode(1)), Is.EqualTo((List<string>)["Set the day registration opens."]));
        Assert.That(Missing(quiz, Episode(1) with { StartsAt = null }), Is.EqualTo((List<string>)["Set when the quiz starts."]));
        Assert.That(Missing(quiz with { EndsAt = null }, Episode(1)), Is.EqualTo((List<string>)["Set when the quiz ends."]));
        Assert.That(Missing(quiz, Episode(1, 0)), Is.EqualTo((List<string>)["Add at least one question."]));
        Assert.That(Missing(quiz with { Prizes = [] }, Episode(1)), Is.EqualTo((List<string>)["Add at least one prize."]));
        Assert.That(Missing(quiz with { Prizes = [new Prize("Second", null)] }, Episode(1)), Is.EqualTo((List<string>)["Set the number of winners for the prize Second."]));
    }

    [Test]
    public void A_mega_quiz_needs_only_its_first_episodes_questions_and_a_start_for_every_episode()
    {
        var quiz = Full(Competition.Mega);

        Assert.That(Missing(quiz, Episode(1), Episode(2, 0), Episode(3, 0)), Is.Empty);
        Assert.That(Missing(quiz, Episode(1), Episode(2, 0) with { StartsAt = null }), Is.EqualTo((List<string>)["Set when episode 2 starts."]));
        Assert.That(Missing(quiz with { EndsAt = null }, Episode(1, 0)), Is.EqualTo((List<string>)["Set when the winner announcement episode starts.", "Add at least one question to episode 1."]));
    }

    [Test]
    public void A_mega_quiz_asks_for_its_daily_winners_by_that_name()
    {
        var quiz = Full(Competition.Mega);

        Assert.That(Missing(quiz with { Prizes = [] }, Episode(1)), Is.EqualTo((List<string>)["Set the number of daily winners."]));
        Assert.That(Missing(quiz with { Prizes = [new Prize("Daily", null)] }, Episode(1)), Is.EqualTo((List<string>)["Set the number of daily winners."]));
    }
}
