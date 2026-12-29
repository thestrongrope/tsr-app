using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Assessment.Api.Tests;

/// <summary>The checks of a sent quiz: TC-R2-02, TC-R3-01, TC-G1-01, TC-M1-01, TC-M2-01.</summary>
public sealed class CompetitionCheckTests
{
    private static CompetitionInput Sent(int episodes = 1) => new(
        1, "Synthetic quiz", "S1", null,
        "2027-01-01T09:00:00+05:30", "2027-01-20T22:00:00+05:30", null, 80,
        [new Prize("First", 1)], [" Atlantis ", "  "], null,
        [.. Enumerable.Range(1, episodes).Select(n => new EpisodeInput(null, $"2027-01-{n + 1:00}T21:00:00+05:30"))], false, 2, null);

    private static string? Refused(CompetitionInput input, string kind = Competition.Mega) => CompetitionCheck.Settings(kind, input).Error;

    [Test]
    public void A_full_quiz_is_taken_with_its_episodes_numbered_from_one_and_its_countries_trimmed()
    {
        var save = CompetitionCheck.Settings(Competition.Mega, Sent(3)).Value!;

        Assert.That(save.Episodes.Select(e => e.Number), Is.EqualTo((List<int>)[1, 2, 3]));
        Assert.That(save.Settings.ExcludedCountries, Is.EqualTo((List<string>)["Atlantis"]));
        Assert.That(save.Settings.RegistrationAt, Is.EqualTo(new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.FromMinutes(330))));
        Assert.That(save.Settings.LeavesHomeAt, Is.Null);
        Assert.That(save.Settings.MinimumEpisodes, Is.Null, "none set: all of them");
    }

    [TestCase(0)]
    [TestCase(101)]
    [TestCase(null)]
    public void A_passing_score_outside_1_to_100_is_refused(int? percent) =>
        Assert.That(Refused(Sent() with { PassingPercent = percent }), Is.EqualTo("The passing score must be between 1 and 100."));

    [TestCase(1)]
    [TestCase(100)]
    public void A_passing_score_of_1_and_100_is_taken(int percent) =>
        Assert.That(Refused(Sent() with { PassingPercent = percent }), Is.Null);

    [Test]
    public void Prizes_are_at_most_10_with_a_label_of_60_and_1_to_1000_winners()
    {
        Assert.That(Refused(Sent() with { Prizes = [.. Enumerable.Repeat(new Prize("P", 1), 11)] }, Competition.Grand), Is.EqualTo("There can be at most 10 prizes."));
        Assert.That(Refused(Sent() with { Prizes = [new Prize(new string('p', 61), 1)] }, Competition.Grand), Is.EqualTo("Prize 1: type the prize, up to 60 characters."));
        Assert.That(Refused(Sent() with { Prizes = [new Prize(" ", 1)] }, Competition.Grand), Is.EqualTo("Prize 1: type the prize, up to 60 characters."));
        Assert.That(Refused(Sent() with { Prizes = [new Prize("P", 0)] }, Competition.Grand), Is.EqualTo("Prize 1: the number of winners must be between 1 and 1000."));
        Assert.That(Refused(Sent() with { Prizes = [new Prize("P", 1), new Prize("Q", 1001)] }, Competition.Grand), Is.EqualTo("Prize 2: the number of winners must be between 1 and 1000."));
        Assert.That(Refused(Sent() with { Prizes = [.. Enumerable.Repeat(new Prize(new string('p', 60), 1000), 10)] }, Competition.Grand), Is.Null);
        Assert.That(Refused(Sent() with { Prizes = [new Prize("P", null)] }, Competition.Grand), Is.Null, "saved as a draft; readiness names it");
    }

    [Test]
    public void A_picture_that_is_not_https_and_a_time_without_its_offset_are_refused()
    {
        Assert.That(Refused(Sent() with { WinnersFrameUrl = "http://example.invalid/f.png" }), Is.EqualTo("The winners frame picture must be an https address."));
        Assert.That(Refused(Sent() with { WinnersFrameUrl = "https://example.invalid/a b.png" }), Is.EqualTo("The winners frame picture must be an https address."));
        Assert.That(Refused(Sent() with { EndsAt = "2027-01-20T22:00:00" }), Does.Contain("ends_at"));
        Assert.That(Refused(Sent() with { Title = "a\0b" }), Is.EqualTo("The title holds a character that cannot be saved."));
        Assert.That(Refused(Sent() with { Series = "a\0b" }), Is.EqualTo("The series holds a character that cannot be saved."));
        Assert.That(Refused(Sent() with { ExcludedCountries = ["a\0b"] }), Is.EqualTo("An excluded country holds a character that cannot be saved."));
    }

    [Test]
    public void Texts_and_countries_stay_inside_their_limits()
    {
        string Address(int length) => "https://example.invalid/".PadRight(length, 'a');
        Assert.That(Refused(Sent() with { Title = new('a', 200), Series = new('a', 100), WinnersFrameUrl = Address(2000) }), Is.Null);
        Assert.That(Refused(Sent() with { Title = new('a', 201) }), Is.EqualTo("The title can be at most 200 characters."));
        Assert.That(Refused(Sent() with { Series = new('a', 101) }), Is.EqualTo("The series can be at most 100 characters."));
        Assert.That(Refused(Sent() with { WinnersFrameUrl = Address(2001) }), Is.EqualTo("The winners frame picture can be at most 2000 characters."));
        Assert.That(Refused(Sent() with { ExcludedCountries = [.. Enumerable.Repeat(new string('a', 100), 250)] }), Is.Null);
        Assert.That(Refused(Sent() with { ExcludedCountries = [new('a', 101)] }), Is.EqualTo("An excluded country can be at most 100 characters."));
        Assert.That(Refused(Sent() with { ExcludedCountries = [.. Enumerable.Repeat("a", 251)] }), Is.EqualTo("There can be at most 250 excluded countries."));
    }

    [TestCase("0001-01-01T00:00:00+00:00")]
    [TestCase("9999-12-31T20:00:00+00:00")]
    public void A_date_that_cannot_be_read_back_in_India_time_is_refused(string time) =>
        Assert.That(Refused(Sent() with { LeavesHomeAt = time }), Is.EqualTo("Dates must be between the years 2000 and 2100."));

    [Test]
    public void A_grand_quiz_has_exactly_one_episode()
    {
        Assert.That(Refused(Sent(2), Competition.Grand), Does.Contain("episodes"));
        Assert.That(Refused(Sent(0), Competition.Grand), Does.Contain("episodes"));
        Assert.That(Refused(Sent(1), Competition.Grand), Is.Null);
    }

    [Test]
    public void A_mega_quiz_has_1_to_30_episodes_each_before_the_end()
    {
        Assert.That(Refused(Sent(0)), Does.Contain("episodes"));
        var thirtyOne = Sent() with { Episodes = [.. Enumerable.Repeat(new EpisodeInput(null, null), 31)] };
        Assert.That(Refused(thirtyOne), Is.EqualTo("A Mega quiz can have at most 30 episodes."));
        Assert.That(Refused(thirtyOne with { Episodes = [.. Enumerable.Repeat(new EpisodeInput(null, null), 30)] }), Is.Null);
        Assert.That(Refused(Sent(2) with { EndsAt = "2027-01-03T21:00:00+05:30" }), Is.EqualTo("Episode 2 must start before the winner announcement."));
        Assert.That(Refused(Sent() with { EndsAt = "2027-01-02T21:00:00+05:30" }, Competition.Grand), Is.EqualTo("The quiz must start before it ends."));
    }

    [Test]
    public void The_minimum_is_1_to_the_number_of_episodes()
    {
        Assert.That(Refused(Sent(10) with { MinimumEpisodes = 0 }), Is.EqualTo("Episodes to pass for the overall prizes must be between 1 and 10."));
        Assert.That(Refused(Sent(10) with { MinimumEpisodes = 11 }), Is.EqualTo("Episodes to pass for the overall prizes must be between 1 and 10."));
        Assert.That(CompetitionCheck.Settings(Competition.Mega, Sent(10) with { MinimumEpisodes = 1 }).Value!.Settings.MinimumEpisodes, Is.EqualTo(1));
        Assert.That(CompetitionCheck.Settings(Competition.Mega, Sent(10) with { MinimumEpisodes = 10 }).Value!.Settings.MinimumEpisodes, Is.EqualTo(10));
    }

    private static CompetitionQuestion Question(int? correct = 1, int options = 2) =>
        new("What?", [.. Enumerable.Range(1, options).Select(n => (string?)$"Option {n}")], correct);

    private static string? RefusedQuestions(params CompetitionQuestion[] questions) => CompetitionCheck.Questions(questions).Error;

    [Test]
    public void Questions_with_2_and_6_options_are_taken() =>
        Assert.That(CompetitionCheck.Questions([Question(2, 2), Question(6, 6)]).Value, Has.Count.EqualTo(2));

    [Test]
    public void A_question_without_a_correct_option_among_its_options_is_refused_by_its_number()
    {
        Assert.That(RefusedQuestions(Question(), Question(null)), Is.EqualTo("Question 2: mark the correct option."));
        Assert.That(RefusedQuestions(Question(0)), Is.EqualTo("Question 1: mark the correct option."));
        Assert.That(RefusedQuestions(Question(3, 2)), Is.EqualTo("Question 1: mark the correct option."));
    }

    [Test]
    public void Questions_stay_inside_their_limits()
    {
        const string text = "Question 1: type the question, up to 1000 characters.";
        const string option = "Question 1: fill in option 2, up to 300 characters.";
        Assert.That(RefusedQuestions([.. Enumerable.Repeat(Question(), 51)]), Is.EqualTo("An episode can have at most 50 questions."));
        Assert.That(RefusedQuestions(Question(1, 1)), Is.EqualTo("Question 1: give 2 to 6 options."));
        Assert.That(RefusedQuestions(Question(1, 7)), Is.EqualTo("Question 1: give 2 to 6 options."));
        Assert.That(RefusedQuestions(Question() with { Text = new string('q', 1001) }), Is.EqualTo(text));
        Assert.That(RefusedQuestions(Question() with { Text = " " }), Is.EqualTo(text));
        Assert.That(RefusedQuestions(Question() with { Options = ["a", new string('o', 301)] }), Is.EqualTo(option));
        Assert.That(RefusedQuestions(Question() with { Options = ["a", null] }), Is.EqualTo(option));
        Assert.That(RefusedQuestions([.. Enumerable.Repeat(Question() with { Text = new string('q', 1000) }, 50)]), Is.Null);
        Assert.That(CompetitionCheck.Questions(null).Error, Is.EqualTo("questions is required"));
    }

    [Test]
    public void A_mega_quiz_has_one_list_of_daily_winners_labelled_by_the_server()
    {
        var save = CompetitionCheck.Settings(Competition.Mega, Sent(2) with { Prizes = [new Prize(null, 3)] });

        Assert.That(save.Value!.Settings.Prizes, Is.EqualTo((List<Prize>)[new("Daily", 3)]));
        Assert.That(Refused(Sent(2) with { Prizes = [new Prize("A", 1), new Prize("B", 1)] }), Is.EqualTo("A Mega quiz has one list of daily winners."));
        Assert.That(Refused(Sent(2) with { Prizes = [new Prize(null, 0)] }), Is.EqualTo("The number of daily winners must be between 1 and 1000."));
    }
}
