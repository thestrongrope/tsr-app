using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

public sealed class CompetitionRulesTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 2, 15, 30, 0, TimeSpan.Zero);

    private static Competition Full() => Competition.New(Competition.Grand) with
    {
        Title = "Synthetic quiz",
        EndsAt = Start.AddMinutes(90),
        PassingPercent = 80,
        Prizes = [new("First", 1), new("Second", 12), new("Unset", null)],
        ExcludedCountries = ["Atlantis", "Lemuria"],
        RecentWinnerEpisodes = 1,
        RulesText = "Words of the team.",
    };

    private static List<string> Lines(RulesBody rules) => [.. rules.Sections.SelectMany(s => s.Lines)];

    [Test]
    public void The_sentences_of_the_approved_draft_carry_this_quizs_values()
    {
        var rules = CompetitionRules.Build(Full(), Start, 7);

        Assert.That(rules.Title, Is.EqualTo("Rules of Synthetic quiz"));
        Assert.That(rules.Intro, Is.EqualTo("This quiz is for learning and taking part together. It is not an exam. Everyone is welcome, and you may discuss the questions with family and friends."));
        Assert.That(rules.Sections.Select(s => s.Heading), Is.EqualTo((List<string>)["Taking part", "Prizes and winners", "Winners of recent episodes", "Countries that cannot take part"]));
        Assert.That(Lines(rules), Is.EqualTo((List<string>)
        [
            "Sign in with your TSR account. Each member can enter each episode once.",
            "The quiz is open from 2 January 2027 at 9:00 PM to 2 January 2027 at 10:30 PM (India time). Entries after that are not accepted.",
            "You pass an episode with 6 or more correct answers out of 7. You see your score and the correct answers as soon as you enter.",
            "Prizes: First (1 winner), Second (12 winners)",
            "Winners are drawn at random among the members who passed and can win. A higher score or an earlier entry does not improve your chance.",
            "Nobody wins more than one prize.",
            "Winners are announced with their name and city.",
            "So that prizes reach more people, members who won in the last 1 episode before this quiz are not in the draws this time. They are welcome to take part and see their score.",
            "This quiz is held from India. Because of the Indian laws that apply to us, we cannot accept entries from members whose TSR profile shows one of these countries: Atlantis, Lemuria. This is a legal restriction, not our choice, and we are sorry to those it affects.",
            "If the country in your profile is wrong, please correct it before you enter.",
        ]));
        Assert.That(rules.AddedText, Is.EqualTo("Words of the team."));
    }

    [Test]
    public void A_line_with_an_empty_setting_is_left_out()
    {
        var rules = CompetitionRules.Build(Competition.New(Competition.Grand) with { RecentWinnerEpisodes = 0 }, null, 0);

        Assert.That(rules.Title, Is.EqualTo("Rules of the quiz"));
        Assert.That(rules.Sections.Select(s => s.Heading), Is.EqualTo((List<string>)["Taking part", "Prizes and winners"]));
        Assert.That(Lines(rules), Has.Count.EqualTo(4));
    }
}
