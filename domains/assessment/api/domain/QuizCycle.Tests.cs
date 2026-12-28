using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

/// <summary>When the winners kept in the state belong to an earlier quiz. "Now" is 2026-12-26 22:00 on the IST wall clock.</summary>
[TestFixture]
internal sealed class QuizCycleTests
{
    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 26, 16, 30, 0, TimeSpan.Zero);
    }

    private static bool Earlier(string start, string? drawn, string key = "winners_generated_at", string? today = null)
    {
        var settings = new JsonObject { ["episodes"] = new JsonObject { ["2"] = new JsonObject { ["start"] = "2026-12-28 21:00:00" }, ["1"] = new JsonObject { ["start"] = start } } };
        if (today is not null)
        {
            settings["today_override"] = today;
        }

        var timestamps = new JsonObject();
        if (drawn is not null)
        {
            timestamps[key] = drawn;
        }

        return QuizCycle.WinnersAreFromAnEarlierQuiz(new QuizSettings(settings), timestamps, new FixedClock());
    }

    [TestCase("winners_generated_at")]
    [TestCase("mega_winner_generated_at")]
    [TestCase("mega_student_winner_generated_at")]
    public void Winners_drawn_before_the_first_episode_started_are_an_earlier_quizs(string key) =>
        Assert.That(Earlier("2026-12-26 21:00:00", "2026-12-05T22:01:05+05:30", key), Is.True);

    [TestCase("2026-12-26T21:00:00+05:30")]
    [TestCase("2026-12-26T21:40:00+05:30")]
    public void Winners_drawn_since_the_first_episode_started_are_this_quizs_even_while_it_is_live(string drawn) =>
        Assert.That(Earlier("2026-12-26 21:00:00", drawn), Is.False);

    [Test]
    public void Nothing_is_an_earlier_quizs_before_the_quiz_starts_or_with_an_unknown_date_or_in_a_rehearsal_with_an_override_date()
    {
        Assert.That(Earlier("2026-12-27 21:00:00", "2026-12-05T22:01:05+05:30"), Is.False, "not started");
        Assert.That(Earlier("2026-12-26 21:00:00", null), Is.False, "no draw time");
        Assert.That(Earlier("soon", "2026-12-05T22:01:05+05:30"), Is.False, "the only readable start is episode 2's, which has not started");
        Assert.That(Earlier("2026-12-26 21:00:00", "2026-12-05T22:01:05+05:30", today: "2026-12-26 22:00:00"), Is.False, "override");
    }
}
