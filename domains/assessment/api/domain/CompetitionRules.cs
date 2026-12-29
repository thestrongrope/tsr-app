using System.Globalization;

namespace Tsr.Assessment.Api.Domain;

internal sealed record RulesSection(string Heading, IReadOnlyList<string> Lines);

internal sealed record RulesBody(string Title, string Intro, IReadOnlyList<RulesSection> Sections, string AddedText, string? BannerUrl = null);

/// <summary>
/// The sentences members read about a quiz of our own, word for word as approved (capabilities/quiz-competition.md), with the quiz's values filled in. A line whose setting is empty is left out;
/// no excluded or left-out member is named. Pure.
/// </summary>
internal static class CompetitionRules
{
    public const string WonRecently =
        "Congratulations on your recent win! You're welcome to take part and see your score. So that prizes reach more people, you're not in the draw this time.";

    public const string LeftOutByHand = "You're welcome to take part and see your score. You're not in the draw this time.";

    public const string ProfileIncomplete = "Please complete your profile first. We need your name and country before you can take part.";

    public static string ExcludedFrom(string country) =>
        $"We're sorry, you can't enter this quiz. It is held from India, and the Indian laws that apply to us do not let us accept entries from {country.Trim()}. If this is not where you live, please correct your profile.";

    /// <summary>"Grand" or "Mega", as members read it.</summary>
    public static string KindName(string kind) => kind == Competition.Mega ? "Mega" : "Grand";

    /// <summary>A time as members read it, on the India clock: "2 January 2027 at 9:00 PM".</summary>
    public static string When(DateTimeOffset time) =>
        time.ToOffset(QuizAdmin.WallOffset).ToString("d MMMM yyyy 'at' h:mm tt", CultureInfo.InvariantCulture);

    /// <summary>The rules of a quiz with these episodes.</summary>
    public static RulesBody Build(Competition quiz, IReadOnlyList<CompetitionEpisode> episodes)
    {
        var first = episodes.Count > 0 ? episodes[0] : null;
        var rules = Build(quiz, first?.StartsAt, first?.QuestionCount ?? 0);
        if (quiz.Kind != Competition.Mega)
        {
            return rules;
        }

        int[] asked = [.. episodes.Select(e => e.QuestionCount).Where(count => count > 0).Distinct()];
        return rules with
        {
            Sections = [new("Taking part", MegaTakingPart(quiz, asked)), new("Prizes and winners", MegaWinning(quiz, quiz.MinimumEpisodes ?? episodes.Count)), .. rules.Sections.Skip(2)],
        };
    }

    public static RulesBody Build(Competition quiz, DateTimeOffset? start, int questions)
    {
        var title = quiz.Title.Length > 0 ? quiz.Title : "the quiz";
        List<RulesSection> sections = [new("Taking part", TakingPart(quiz, start, questions)), new("Prizes and winners", Winning(quiz))];
        if (quiz.RecentWinnerEpisodes > 0)
        {
            var episodes = quiz.RecentWinnerEpisodes == 1 ? "episode" : "episodes";
            sections.Add(new("Winners of recent episodes",
                [$"So that prizes reach more people, members who won in the last {quiz.RecentWinnerEpisodes} {episodes} before this quiz are not in the draws this time. They are welcome to take part and see their score."]));
        }

        if (quiz.ExcludedCountries.Count > 0)
        {
            sections.Add(new("Countries that cannot take part",
            [
                $"This quiz is held from India. Because of the Indian laws that apply to us, we cannot accept entries from members whose TSR profile shows one of these countries: {string.Join(", ", quiz.ExcludedCountries)}. This is a legal restriction, not our choice, and we are sorry to those it affects.",
                "If the country in your profile is wrong, please correct it before you enter.",
            ]));
        }

        return new RulesBody(
            $"Rules of {title}",
            "This quiz is for learning and taking part together. It is not an exam. Everyone is welcome, and you may discuss the questions with family and friends.",
            sections,
            quiz.RulesText);
    }

    private const string SignIn = "Sign in with your TSR account. Each member can enter each episode once.";
    private const string AtRandom = "Winners are drawn at random among the members who passed and can win. A higher score or an earlier entry does not improve your chance.";
    private const string Announced = "Winners are announced with their name and city.";
    private const string SeeAtOnce = "You see your score and the correct answers as soon as you enter.";

    /// <summary>The pass line gives the number of answers; when a Mega quiz's episodes differ in their number of questions, the share of them.</summary>
    private static List<string> MegaTakingPart(Competition quiz, int[] asked)
    {
        var lines = new List<string> { SignIn };
        if (quiz.EndsAt is { } closes)
        {
            lines.Add($"A new episode opens on each day of the quiz. Once open, you can answer it on any day until the winner announcement episode on {When(closes)} (India time).");
        }

        if (asked.Length == 1)
        {
            lines.Add($"You pass an episode with {CompetitionPlay.PassCount(asked[0], quiz.PassingPercent)} or more correct answers out of {asked[0]}. {SeeAtOnce}");
        }
        else if (asked.Length > 1)
        {
            lines.Add($"You pass an episode with {quiz.PassingPercent}% or more correct answers. {SeeAtOnce}");
        }

        return lines;
    }

    private static List<string> MegaWinning(Competition quiz, int minimum)
    {
        var lines = new List<string>();
        if (quiz.Prizes.Count > 0 && quiz.Prizes[0].Winners is { } winners)
        {
            lines.Add($"{winners} daily {(winners == 1 ? "winner" : "winners")} for every episode.");
        }

        lines.Add(AtRandom);
        lines.Add("An episode's winners are drawn among those who have passed it by the time of its draw. You can still answer it later: it then counts towards the overall prizes, but not for that day's prizes.");
        lines.Add($"The overall winner, and the winner among TSR students, are drawn among members who passed at least {minimum} {(minimum == 1 ? "episode" : "episodes")}, on any days.");
        lines.Add("Nobody wins more than one episode prize, and a member who won an episode prize cannot win an overall prize.");
        lines.Add(Announced);
        return lines;
    }

    private static List<string> TakingPart(Competition quiz, DateTimeOffset? start, int questions)
    {
        var lines = new List<string> { SignIn };
        if (start is { } opens && quiz.EndsAt is { } closes)
        {
            lines.Add($"The quiz is open from {When(opens)} to {When(closes)} (India time). Entries after that are not accepted.");
        }

        if (questions > 0)
        {
            lines.Add($"You pass an episode with {CompetitionPlay.PassCount(questions, quiz.PassingPercent)} or more correct answers out of {questions}. {SeeAtOnce}");
        }

        return lines;
    }

    private static List<string> Winning(Competition quiz)
    {
        var lines = new List<string>();
        var prizes = quiz.Prizes.Where(p => p.Winners is not null).Select(p => $"{p.Label} ({p.Winners} {(p.Winners == 1 ? "winner" : "winners")})").ToList();
        if (prizes.Count > 0)
        {
            lines.Add("Prizes: " + string.Join(", ", prizes));
        }

        lines.Add(AtRandom);
        lines.Add("Nobody wins more than one prize.");
        lines.Add(Announced);
        return lines;
    }
}
