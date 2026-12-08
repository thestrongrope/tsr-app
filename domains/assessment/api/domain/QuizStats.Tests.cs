using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Unit tests of the city statistics rules (PHP web/score/stats.php get_quiz_stats): the city key, the filters, the figures and the winners list.</summary>
[TestFixture]
internal sealed class QuizStatsTests
{
    private static readonly List<string> BothCitiesAndNone = ["Mumbai, India", "Pune, India", string.Empty];
    private static readonly List<string> TwoCities = ["Mumbai, India", "Pune, India"];
    private static readonly List<string> OnePune = ["Pune, India"];
    private static readonly List<int> Mumbai = [101, 102];
    private static readonly List<int> Three = [101, 102, 103];
    private static readonly List<int> SortedIds = [3, 1, 2, 4];

    private static JsonArray Scoreboard() => JsonNode.Parse(
        """
        [[1, 101, "A", "Mumbai, India", "10 / 10", "5 / 10"],
         [2, 102, "B", "Kalyan, India", "10 / 10", ""],
         [3, 103, "C", "Pune, India", "", "10 / 10"],
         [4, 104, "D", "Pune", "", ""]]
        """)!.AsArray();

    private static JsonObject Participants() => JsonNode.Parse(
        """{"1": [{"token": 101, "score": "10 / 10"}, {"token": "102", "score": "10 / 10"}, {"token": 101, "score": "9 / 10"}], "2": [{"token": 103, "score": "10 / 10"}]}""")!.AsObject();

    private static JsonObject Winners() => JsonNode.Parse(
        """
        {"1": [{"episode": 1, "prize": 1, "token": 101}],
         "2": [{"episode": 2, "prize": 1, "token": 103}, {"episode": 2, "prize": 2, "token": 101}],
         "mega": {"episode": "MEGA", "prize": "MEGA", "token": 102},
         "mega_student": {}}
        """)!.AsObject();

    [TestCase("Mumbai, India", "Mumbai, India")]
    [TestCase("MUMBAI, INDIA", "Mumbai, India")]
    [TestCase("Kalyan, India", "Mumbai, India")]
    [TestCase("Pune, India", "Pune, India")]
    [TestCase("Pune", "")]
    [TestCase("", "")]
    [TestCase("pune, india, extra", "Pune, India")]
    public void A_stored_city_is_split_lowered_capitalised_and_normalised_as_the_stats_page_does(string stored, string expected) =>
        Assert.That(QuizStats.CityKey(stored), Is.EqualTo(expected));

    [Test]
    public void The_city_figures_count_participation_per_episode_and_distinct_members_sorted_by_members()
    {
        var figures = QuizStats.Figures(Scoreboard(), 2, Winners(), Participants(), null, false, 30);

        var cities = figures["cities"]!.AsArray();
        Assert.That(cities.Select(c => c!["city"]!.GetValue<string>()), Is.EqualTo(BothCitiesAndNone));
        Assert.That(cities[0]!["rank"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(cities[0]!["total"]!.GetValue<int>(), Is.EqualTo(2));
        Assert.That(cities[0]!["by_episode"]!.ToJsonString(), Is.EqualTo("""{"1":2,"2":1}"""));
        Assert.That(cities[1]!["by_episode"]!.ToJsonString(), Is.EqualTo("""{"1":0,"2":1}"""));
        Assert.That(cities[2]!["total"]!.GetValue<int>(), Is.Zero, "a city whose members never took part is still listed, last");
    }

    [Test]
    public void The_totals_row_counts_participants_valid_members_and_winners()
    {
        var totals = QuizStats.Figures(Scoreboard(), 2, Winners(), Participants(), null, false, 30)["totals"]!;

        Assert.That(totals["participants"]!.ToJsonString(), Is.EqualTo("""{"total":3,"by_episode":{"1":3,"2":1}}"""), "a submission counts per episode, a member once in the total");
        Assert.That(totals["valid"]!.ToJsonString(), Is.EqualTo("""{"total":3,"by_episode":{"1":2,"2":2}}"""));
        Assert.That(totals["winners"]!.ToJsonString(), Is.EqualTo("""{"total":4,"by_episode":{"1":1,"2":2}}"""), "the Mega winner counts in the total only");
    }

    [Test]
    public void Only_winners_keeps_members_with_a_full_score_in_some_episode()
    {
        var figures = QuizStats.Figures(Scoreboard(), 2, Winners(), Participants(), null, true, 30);

        Assert.That(figures["cities"]!.AsArray().Select(c => c!["city"]!.GetValue<string>()), Is.EqualTo(TwoCities));
        Assert.That(figures["totals"]!["valid"]!["total"]!.GetValue<int>(), Is.EqualTo(3));
    }

    [Test]
    public void Only_students_keeps_enrolled_members_and_max_limits_the_rows_but_not_the_totals()
    {
        var figures = QuizStats.Figures(Scoreboard(), 2, Winners(), Participants(), new HashSet<int> { 103 }, false, 1);

        Assert.That(figures["cities"]!.AsArray().Select(c => c!["city"]!.GetValue<string>()), Is.EqualTo(OnePune));
        var all = QuizStats.Figures(Scoreboard(), 2, Winners(), Participants(), null, false, 1);
        Assert.That(all["cities"]!.AsArray(), Has.Count.EqualTo(1));
        Assert.That(all["city_count"]!.GetValue<int>(), Is.EqualTo(3));
        Assert.That(all["totals"]!["valid"]!["total"]!.GetValue<int>(), Is.EqualTo(3));
    }

    [Test]
    public void Episodes_after_the_quiz_day_are_ignored()
    {
        var figures = QuizStats.Figures(Scoreboard(), 1, Winners(), Participants(), null, false, 30);

        Assert.That(figures["cities"]![0]!["by_episode"]!.ToJsonString(), Is.EqualTo("""{"1":2}"""));
        Assert.That(figures["cities"]![1]!["total"]!.GetValue<int>(), Is.Zero);
    }

    [Test]
    public void The_members_of_a_city_are_its_participants_and_an_unknown_city_has_none()
    {
        Assert.That(QuizStats.CityTokens(Scoreboard(), 2, null, false, "Mumbai, India"), Is.EqualTo(Mumbai));
        Assert.That(QuizStats.CityTokens(Scoreboard(), 2, null, false, "Nowhere"), Is.Empty);
    }

    [Test]
    public void The_winners_list_keeps_the_last_prize_of_a_member_and_sorts_by_episode_then_prize_as_text()
    {
        var info = QuizStats.WinnerInfo(Winners());

        Assert.That(info.Keys.OrderBy(k => k), Is.EqualTo(Three));
        Assert.That(info[101], Is.EqualTo(("2", "2")), "a member who won twice shows the last prize, as PHP");
        Assert.That(info[102], Is.EqualTo(("MEGA", "MEGA")));
        var sorted = QuizStats.SortWinners([(1, "2", "10"), (2, "2", "2"), (3, "1", "5"), (4, "MEGA", "MEGA")], x => (x.Item2, x.Item3));
        Assert.That(sorted.Select(x => x.Item1), Is.EqualTo(SortedIds));
    }

    [TestCase("1", "Less than 15")]
    [TestCase("2", "15 to 25")]
    [TestCase("3", "26 to 40")]
    [TestCase("4", "Above 40")]
    [TestCase("0", "Not specified")]
    [TestCase("9", "Not specified")]
    [TestCase("", "Not specified")]
    [TestCase(null, "Not specified")]
    [TestCase("abc", "Not specified")]
    public void An_age_range_is_one_of_four_labels_and_anything_else_is_not_specified(string? stored, string expected) =>
        Assert.That(QuizStats.AgeRangeLabel(stored), Is.EqualTo(expected));
}
