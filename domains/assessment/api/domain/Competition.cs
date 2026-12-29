using System.Globalization;
using System.Text.RegularExpressions;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The seven colours of a quiz, each <c>#rrggbb</c>.</summary>
internal sealed record CompetitionColors(string? Heading, string? SubHeading, string? Odd, string? Even, string? Background, string? Text, string? HeadingText)
{
    /// <summary>The Home banner's four, and the light rows and white heading text of the winners reveal.</summary>
    public static CompetitionColors Default { get; } = new("#ae3242", "#510d25", "#f2f2f2", "#ffffff", "#ffffff", "#000000", "#ffffff");
}

/// <summary>A prize: its label and how many win it (null until the admin sets it).</summary>
internal sealed record Prize(string? Label, int? Winners);

/// <summary>A quiz's settings as stored. <paramref name="MinimumEpisodes"/> null means all of them.</summary>
internal sealed record Competition(
    string Kind,
    string Title,
    string Series,
    string? BannerUrl,
    string? WinnersFrameUrl,
    CompetitionColors Colors,
    DateTimeOffset? RegistrationAt,
    DateTimeOffset? EndsAt,
    DateTimeOffset? LeavesHomeAt,
    int PassingPercent,
    IReadOnlyList<Prize> Prizes,
    IReadOnlyList<string> ExcludedCountries,
    int? MinimumEpisodes)
{
    public const string Grand = "grand";
    public const string Mega = "mega";

    public static Competition New(string kind) =>
        new(kind, string.Empty, string.Empty, null, null, CompetitionColors.Default, null, null, null, 100, [], [], null);
}

/// <summary>An episode of a quiz. <paramref name="Id"/> is null for one that is not saved yet.</summary>
internal sealed record CompetitionEpisode(int? Id, int Number, DateTimeOffset? StartsAt, int QuestionCount);

/// <summary>A question with its options; <paramref name="CorrectOption"/> counts from 1.</summary>
internal sealed record CompetitionQuestion(string? Text, IReadOnlyList<string?>? Options, int? CorrectOption);

/// <summary>An episode as a save sends it: the saved one's id, or none for a new one.</summary>
internal sealed record EpisodeInput(int? Id, string? StartsAt);

/// <summary>The body of a save: the whole quiz, and the version it was read at.</summary>
internal sealed record CompetitionInput(
    int? Version,
    string? Title,
    string? Series,
    string? BannerUrl,
    string? WinnersFrameUrl,
    CompetitionColors? Colors,
    string? RegistrationAt,
    string? EndsAt,
    string? LeavesHomeAt,
    int? PassingPercent,
    IReadOnlyList<Prize?>? Prizes,
    IReadOnlyList<string?>? ExcludedCountries,
    int? MinimumEpisodes,
    IReadOnlyList<EpisodeInput?>? Episodes,
    bool RemoveQuestions);

/// <summary>A checked save: the settings and the episodes, numbered from 1 in the order sent.</summary>
internal sealed record CompetitionSave(int Version, Competition Settings, IReadOnlyList<CompetitionEpisode> Episodes, bool RemoveQuestions);

/// <summary>The body of a save of one episode's questions.</summary>
internal sealed record QuestionsInput(int? Version, IReadOnlyList<CompetitionQuestion?>? Questions);

/// <summary>The checks of a sent quiz (pure). A refusal names the field.</summary>
internal static partial class CompetitionCheck
{
    private const int MaxPrizes = 10;
    private const int MaxPrizeLabel = 60;
    private const int MaxWinners = 1000;
    private const int MaxQuestions = 50;
    private const int MaxQuestionText = 1000;
    private const int MaxOptionText = 300;
    private const int MinOptions = 2;
    private const int MaxOptions = 6;

    [GeneratedRegex("^#[0-9a-fA-F]{6}\\z")]
    private static partial Regex Colour();

    public static Result<CompetitionSave> Settings(string kind, CompetitionInput input)
    {
        var registration = Time(input.RegistrationAt, "registration_at");
        var ends = Time(input.EndsAt, "ends_at");
        var leaves = Time(input.LeavesHomeAt, "leaves_home_at");
        var episodes = Episodes(kind, input.Episodes, ends.Value);
        var error = (input.Version is null ? "version is required" : null)
            ?? registration.Error ?? ends.Error ?? leaves.Error ?? episodes.Error
            ?? Texts(input) ?? Colours(input.Colors) ?? Scoring(input) ?? Prizes(input.Prizes) ?? Countries(input.ExcludedCountries);
        if (error is not null)
        {
            return Result.Fail<CompetitionSave>(error);
        }

        var settings = new Competition(
            kind,
            input.Title?.Trim() ?? string.Empty,
            input.Series?.Trim() ?? string.Empty,
            Filled(input.BannerUrl),
            Filled(input.WinnersFrameUrl),
            input.Colors!,
            registration.Value,
            ends.Value,
            leaves.Value,
            input.PassingPercent!.Value,
            [.. (input.Prizes ?? []).Select(p => new Prize(p!.Label!.Trim(), p.Winners))],
            [.. (input.ExcludedCountries ?? []).Select(c => c!.Trim()).Where(c => c.Length > 0)],
            kind == Competition.Mega ? input.MinimumEpisodes : null);
        return Result.Ok(new CompetitionSave(input.Version!.Value, settings, episodes.Value!, input.RemoveQuestions));
    }

    public static Result<IReadOnlyList<CompetitionQuestion>> Questions(IReadOnlyList<CompetitionQuestion?>? sent)
    {
        if (sent is null || sent.Count > MaxQuestions)
        {
            return Result.Fail<IReadOnlyList<CompetitionQuestion>>($"questions must be a list of at most {MaxQuestions}");
        }

        var error = sent.Select((question, i) => Question(question, $"questions[{i}]")).FirstOrDefault(e => e is not null);
        return error is null
            ? Result.Ok<IReadOnlyList<CompetitionQuestion>>([.. sent.Select(q => q!)])
            : Result.Fail<IReadOnlyList<CompetitionQuestion>>(error);
    }

    private static string? Question(CompetitionQuestion? question, string field)
    {
        if (question is null)
        {
            return $"{field} is empty";
        }

        if (question.Options is not { Count: >= MinOptions and <= MaxOptions } options)
        {
            return $"{field}.options must be {MinOptions} to {MaxOptions} options";
        }

        var optionError = options.Select((option, i) => Required(option, MaxOptionText, $"{field}.options[{i}]")).FirstOrDefault(e => e is not null);
        return Required(question.Text, MaxQuestionText, $"{field}.text")
            ?? optionError
            ?? (question.CorrectOption is { } correct && correct >= 1 && correct <= options.Count ? null : $"{field}.correct_option must be the number of one of its options");
    }

    private static string? Required(string? text, int max, string field) =>
        string.IsNullOrWhiteSpace(text) || text.Length > max || text.Contains('\0', StringComparison.Ordinal)
            ? $"{field} must be 1 to {max} characters"
            : null;

    private static string? Filled(string? text) => string.IsNullOrEmpty(text) ? null : text;

    // The database refuses a NUL, so it is refused here with the field's name.
    private static string? NoNul(string? text, string field) =>
        text is not null && text.Contains('\0', StringComparison.Ordinal) ? $"{field} holds a character that cannot be saved" : null;

    private static string? Picture(string? address, string field) =>
        Filled(address) is null || QuizOverview.HttpsAddress(address) is not null ? null : $"{field} must be an https address";

    private static string? Texts(CompetitionInput input) =>
        NoNul(input.Title, "title") ?? NoNul(input.Series, "series")
        ?? NoNul(input.BannerUrl, "banner_url") ?? Picture(input.BannerUrl, "banner_url")
        ?? NoNul(input.WinnersFrameUrl, "winners_frame_url") ?? Picture(input.WinnersFrameUrl, "winners_frame_url");

    private static (DateTimeOffset? Value, string? Error) Time(string? text, string field)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (null, null);
        }

        return DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? (time, null)
            : (null, $"{field} must be a date and time with its offset, as 2027-01-05T19:00:00+05:30");
    }

    private static string? Colours(CompetitionColors? colors)
    {
        if (colors is null)
        {
            return "colors is required";
        }

        (string Name, string? Value)[] all =
        [
            ("heading", colors.Heading), ("sub_heading", colors.SubHeading), ("odd", colors.Odd), ("even", colors.Even),
            ("background", colors.Background), ("text", colors.Text), ("heading_text", colors.HeadingText),
        ];
        var wrong = all.FirstOrDefault(c => c.Value is null || !Colour().IsMatch(c.Value)).Name;
        return wrong is null ? null : $"colors.{wrong} must be #rrggbb";
    }

    private static string? Scoring(CompetitionInput input)
    {
        if (input.PassingPercent is not (>= 1 and <= 100))
        {
            return "passing_percent must be between 1 and 100";
        }

        var episodes = input.Episodes?.Count ?? 0;
        return input.MinimumEpisodes is { } minimum && (minimum < 1 || minimum > episodes)
            ? $"minimum_episodes must be between 1 and the number of episodes ({episodes})"
            : null;
    }

    private static string? Prizes(IReadOnlyList<Prize?>? prizes)
    {
        if (prizes is null)
        {
            return null;
        }

        return prizes.Count > MaxPrizes
            ? $"prizes must be at most {MaxPrizes}"
            : prizes.Select((prize, i) => OnePrize(prize, $"prizes[{i}]")).FirstOrDefault(e => e is not null);
    }

    private static string? OnePrize(Prize? prize, string field) =>
        Required(prize?.Label, MaxPrizeLabel, $"{field}.label")
        ?? (prize!.Winners is null or (>= 1 and <= MaxWinners) ? null : $"{field}.winners must be between 1 and {MaxWinners}");

    private static string? Countries(IReadOnlyList<string?>? countries) =>
        countries is null || countries.All(c => c is not null && !c.Contains('\0', StringComparison.Ordinal))
            ? null
            : "excluded_countries must be a list of country names";

    private static Result<IReadOnlyList<CompetitionEpisode>> Episodes(string kind, IReadOnlyList<EpisodeInput?>? sent, DateTimeOffset? ends)
    {
        var most = kind == Competition.Grand ? 1 : QuizSettings.MaxEpisodes;
        if (sent is null || sent.Count < 1 || sent.Count > most || sent.Any(e => e is null))
        {
            return Result.Fail<IReadOnlyList<CompetitionEpisode>>(
                kind == Competition.Grand ? "episodes: a Grand quiz has exactly one" : $"episodes must be 1 to {most}");
        }

        var episodes = new List<CompetitionEpisode>();
        foreach (var (input, index) in sent.Select((e, i) => (e!, i)))
        {
            var field = $"episodes[{index}].starts_at";
            var start = Time(input.StartsAt, field);
            var error = start.Error ?? (start.Value >= ends ? $"{field} must be before the end" : null);
            if (error is not null)
            {
                return Result.Fail<IReadOnlyList<CompetitionEpisode>>(error);
            }

            episodes.Add(new CompetitionEpisode(input.Id, index + 1, start.Value, 0));
        }

        return episodes.Select(e => e.Id).OfType<int>().GroupBy(id => id).Any(g => g.Count() > 1)
            ? Result.Fail<IReadOnlyList<CompetitionEpisode>>("episodes: the same episode is listed twice")
            : Result.Ok<IReadOnlyList<CompetitionEpisode>>(episodes);
    }
}
