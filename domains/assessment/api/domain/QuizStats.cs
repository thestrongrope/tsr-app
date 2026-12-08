using System.Globalization;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// The quiz competition's participation statistics by city (PHP web/score/stats.php get_quiz_stats), pure: the state documents in, figures out. The scoreboard row is
/// [counter, token, name, "City, Country", one score text per episode]; a member took part in an episode when its cell is truthy (PHP), and "won" an episode with a full score (read_scoreboard's default of 100 percent).
/// The city of a row is its stored text split at the comma, each part lower cased (ASCII only) then capitalised, then normalised again (PHP stats.php:51-60), so it can differ from the scoreboard's own text.
/// </summary>
internal static class QuizStats
{
    private const string NotSpecified = "Not specified";
    private static readonly string[] AgeRanges = ["Less than 15", "15 to 25", "26 to 40", "Above 40"];

    /// <summary>The city a stored "City, Country" text counts under; "" when it cannot be normalised (PHP's null array key).</summary>
    public static string CityKey(string? stored)
    {
        var parts = (stored ?? string.Empty).Split(',');
        var city = QuizEligibility.AsciiLower(parts[0]).UpperWords();
        var country = parts.Length > 1 ? QuizEligibility.AsciiLower(parts[1]).UpperWords() : null;
        return QuizEligibility.NormalizeCityAndCountry(city, country) ?? string.Empty;
    }

    /// <summary>PHP age_range_name: ids 1 to 4 have a label; any other value answers "Not specified" (the table of PHP is not kept, the four labels are fixed).</summary>
    public static string AgeRangeLabel(string? stored)
    {
        var id = PhpValue.IntOfText(stored ?? string.Empty);
        return id is >= 1 and <= 4 ? AgeRanges[id - 1] : NotSpecified;
    }

    public static string NotSpecifiedLabel => NotSpecified;

    /// <summary>When the scoreboard was downloaded, as stored (date and time with a T); null when it never was.</summary>
    public static string? AsOf(JsonObject timestamps) =>
        QuizOverview.Text(timestamps["scoreboard_downloaded_at"]) is { Length: > 0 } at && at != "0" ? at.Replace(' ', 'T') : null;

    private sealed class City
    {
        public SortedDictionary<int, int> Episodes { get; } = [];

        public List<int> Tokens { get; } = [];

        public HashSet<int> TokenSet { get; } = [];
    }

    /// <summary>The cities in order of first appearance (PHP array order), counting only members the filters keep and episodes up to the quiz day.</summary>
    private static Dictionary<string, City> Collect(JsonArray scoreboard, long quizDay, IReadOnlySet<int>? students, bool onlyWinners)
    {
        var cities = new Dictionary<string, City>(StringComparer.Ordinal);
        foreach (var row in scoreboard.OfType<JsonArray>().Where(r => r.Count > 3))
        {
            var token = (int)Math.Clamp(PhpValue.IntOfText(QuizOverview.Text(row[1]) ?? string.Empty), int.MinValue, int.MaxValue);
            if ((onlyWinners && WonEpisodes(row) == 0) || (students is not null && !students.Contains(token)))
            {
                continue;
            }

            var key = CityKey(QuizOverview.Text(row[3]));
            if (!cities.TryGetValue(key, out var city))
            {
                city = new City();
                cities[key] = city;
            }

            for (var column = 4; column < row.Count && column - 3 <= quizDay; column++)
            {
                var episode = column - 3;
                city.Episodes.TryAdd(episode, 0);
                if (!Truthy(row[column]))
                {
                    continue;
                }

                city.Episodes[episode]++;
                if (city.TokenSet.Add(token))
                {
                    city.Tokens.Add(token);
                }
            }
        }

        return cities;
    }

    private static int WonEpisodes(JsonArray row)
    {
        var won = 0;
        for (var column = 4; column < row.Count; column++)
        {
            if (Truthy(row[column]) && QuizEligibility.ScorePasses(QuizOverview.Text(row[column]) ?? string.Empty, 100))
            {
                won++;
            }
        }

        return won;
    }

    /// <summary>PHP truthiness of a scoreboard cell: null, "", "0", 0 and false are false.</summary>
    private static bool Truthy(JsonNode? cell) => QuizOverview.Text(cell) is { } text && text is not ("" or "0" or "0.0" or "false");

    /// <summary>The members of one city (distinct, in scoreboard order) under the same filters as the figures; none for a city that has no row.</summary>
    public static List<int> CityTokens(JsonArray scoreboard, long quizDay, IReadOnlySet<int>? students, bool onlyWinners, string city) =>
        Collect(scoreboard, quizDay, students, onlyWinners).TryGetValue(city, out var found) ? found.Tokens : [];

    /// <summary>The figures page: totals (participants, valid members, winners) and the cities by distinct members, descending (stable), the first <paramref name="maxCities"/> of them.</summary>
    public static JsonObject Figures(JsonArray scoreboard, long quizDay, JsonObject winners, JsonObject participants, IReadOnlySet<int>? students, bool onlyWinners, int maxCities)
    {
        var cities = Collect(scoreboard, quizDay, students, onlyWinners);
        var ranked = cities.OrderByDescending(c => c.Value.Tokens.Count).ToList();
        var validByEpisode = new SortedDictionary<int, int>();
        var validTokens = new HashSet<int>();
        foreach (var city in cities.Values)
        {
            validTokens.UnionWith(city.Tokens);
            foreach (var (episode, count) in city.Episodes)
            {
                validByEpisode[episode] = validByEpisode.GetValueOrDefault(episode) + count;
            }
        }

        var rows = new JsonArray();
        for (var i = 0; i < ranked.Count && i < maxCities; i++)
        {
            rows.Add((JsonNode)new JsonObject { ["rank"] = i + 1, ["city"] = ranked[i].Key, ["total"] = ranked[i].Value.Tokens.Count, ["by_episode"] = Counts(ranked[i].Value.Episodes) });
        }

        return new JsonObject
        {
            ["quiz_day"] = quizDay,
            ["totals"] = new JsonObject { ["participants"] = ParticipantTotals(participants, quizDay), ["valid"] = new JsonObject { ["total"] = validTokens.Count, ["by_episode"] = Counts(validByEpisode) }, ["winners"] = WinnerTotals(winners, quizDay) },
            ["city_count"] = cities.Count,
            ["cities"] = rows,
        };
    }

    private static JsonObject Counts(IEnumerable<KeyValuePair<int, int>> byEpisode)
    {
        var counts = new JsonObject();
        foreach (var (episode, count) in byEpisode)
        {
            counts[episode.ToString(CultureInfo.InvariantCulture)] = count;
        }

        return counts;
    }

    private static JsonObject ParticipantTotals(JsonObject participants, long quizDay)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        var byEpisode = new SortedDictionary<int, int>();
        foreach (var (key, value) in participants)
        {
            var entries = (value as JsonArray)?.OfType<JsonObject>().ToList() ?? [];
            tokens.UnionWith(entries.Select(e => QuizOverview.Text(e["token"]) ?? string.Empty));
            if (int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var episode) && episode <= quizDay)
            {
                byEpisode[episode] = entries.Count;
            }
        }

        for (var episode = 1; episode <= quizDay; episode++)
        {
            byEpisode.TryAdd(episode, 0);
        }

        return new JsonObject { ["total"] = tokens.Count, ["by_episode"] = Counts(byEpisode) };
    }

    private static JsonObject WinnerTotals(JsonObject winners, long quizDay)
    {
        var total = 0;
        var byEpisode = new SortedDictionary<int, int>();
        for (var episode = 1; episode <= quizDay; episode++)
        {
            byEpisode[episode] = 0;
        }

        foreach (var winner in WinnerEntries(winners))
        {
            total++;
            if (int.TryParse(QuizOverview.Text(winner["episode"]), NumberStyles.None, CultureInfo.InvariantCulture, out var episode) && byEpisode.TryGetValue(episode, out var seen))
            {
                byEpisode[episode] = seen + 1;
            }
        }

        return new JsonObject { ["total"] = total, ["by_episode"] = Counts(byEpisode) };
    }

    /// <summary>Every winner of the document: the lists of the days, and the single "mega" and "mega_student" entries (an empty one is not a winner; PHP would count it).</summary>
    private static IEnumerable<JsonObject> WinnerEntries(JsonObject winners)
    {
        foreach (var (key, value) in winners)
        {
            if (key is "mega" or "mega_student")
            {
                if (value is JsonObject { Count: > 0 } single)
                {
                    yield return single;
                }

                continue;
            }

            foreach (var winner in (value as JsonArray)?.OfType<JsonObject>() ?? [])
            {
                yield return winner;
            }
        }
    }

    /// <summary>Per winning token the episode and prize as text; a member who won twice keeps the last (PHP overwrites its map).</summary>
    public static Dictionary<int, (string Episode, string Prize)> WinnerInfo(JsonObject winners)
    {
        var info = new Dictionary<int, (string, string)>();
        foreach (var winner in WinnerEntries(winners))
        {
            if (QuizOverview.Text(winner["token"]) is { } token)
            {
                var id = (int)Math.Clamp(PhpValue.IntOfText(token), int.MinValue, int.MaxValue);
                info[id] = (QuizOverview.Text(winner["episode"]) ?? string.Empty, QuizOverview.Text(winner["prize"]) ?? string.Empty);
            }
        }

        return info;
    }

    /// <summary>PHP usort with strcmp on the episode and then the prize, as text (so "10" comes before "2"); stable.</summary>
    public static List<T> SortWinners<T>(IEnumerable<T> rows, Func<T, (string Episode, string Prize)> key) =>
        rows.OrderBy(r => key(r).Episode, StringComparer.Ordinal).ThenBy(r => key(r).Prize, StringComparer.Ordinal).ToList();
}
