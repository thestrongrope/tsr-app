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

/// <summary>
/// The checks of a sent quiz (pure). A refusal a quiz admin can reach from the screens is a sentence that names the thing as the screen does, and never
/// holds a question's or an option's text; one only a wrong client can cause names the field.
/// </summary>
internal static partial class CompetitionCheck
{
    private const int MaxTitle = 200;
    private const int MaxSeries = 100;
    private const int MaxAddress = 2000;
    private const int MaxCountries = 250;
    private const int MaxCountry = 100;
    private const int FirstYear = 2000;
    private const int LastYear = 2100;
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
            return Result.Fail<IReadOnlyList<CompetitionQuestion>>(sent is null ? "questions is required" : $"An episode can have at most {MaxQuestions} questions.");
        }

        var error = sent.Select((question, i) => Question(question, i + 1)).FirstOrDefault(e => e is not null);
        return error is null
            ? Result.Ok<IReadOnlyList<CompetitionQuestion>>([.. sent.Select(q => q!)])
            : Result.Fail<IReadOnlyList<CompetitionQuestion>>(error);
    }

    private static string? Question(CompetitionQuestion? question, int number)
    {
        if (question is null)
        {
            return $"questions[{number - 1}] is empty";
        }

        if (question.Options is not { Count: >= MinOptions and <= MaxOptions } options)
        {
            return $"Question {number}: give {MinOptions} to {MaxOptions} options.";
        }

        if (!Fits(question.Text, MaxQuestionText))
        {
            return $"Question {number}: type the question, up to {MaxQuestionText} characters.";
        }

        var wrong = options.Select((option, i) => (option, i)).Where(o => !Fits(o.option, MaxOptionText)).Select(o => (int?)o.i + 1).FirstOrDefault();
        if (wrong is not null)
        {
            return $"Question {number}: fill in option {wrong}, up to {MaxOptionText} characters.";
        }

        return question.CorrectOption is { } correct && correct >= 1 && correct <= options.Count ? null : $"Question {number}: mark the correct option.";
    }

    private static bool Fits(string? text, int max) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= max && !text.Contains('\0', StringComparison.Ordinal);

    private static string? Filled(string? text) => string.IsNullOrEmpty(text) ? null : text;

    // The database refuses a NUL, so it is refused here with the field's name.
    private static string? Optional(string? text, int max, string name)
    {
        if (text?.Length > max)
        {
            return $"{name} can be at most {max} characters.";
        }

        return text is not null && text.Contains('\0', StringComparison.Ordinal) ? $"{name} holds a character that cannot be saved." : null;
    }

    private static string? Picture(string? address, string name) =>
        Optional(address, MaxAddress, name) ?? (Filled(address) is null || QuizOverview.HttpsAddress(address) is not null ? null : $"{name} must be an https address.");

    private static string? Texts(CompetitionInput input) =>
        Optional(input.Title, MaxTitle, "The title") ?? Optional(input.Series, MaxSeries, "The series")
        ?? Picture(input.BannerUrl, "The banner picture") ?? Picture(input.WinnersFrameUrl, "The winners frame picture");

    private static (DateTimeOffset? Value, string? Error) Time(string? text, string field)
    {
        if (string.IsNullOrEmpty(text))
        {
            return (null, null);
        }

        if (!DateTimeOffset.TryParseExact(text, "yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            return (null, $"{field} must be a date and time with its offset, as 2027-01-05T19:00:00+05:30");
        }

        // A time at either end of the calendar cannot be moved to India time when it is read back.
        return time.Year is >= FirstYear and <= LastYear ? (time, null) : (null, $"Dates must be between the years {FirstYear} and {LastYear}.");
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
        return wrong is null ? null : $"Colour {wrong.Replace('_', ' ')} must look like #a1b2c3.";
    }

    private static string? Scoring(CompetitionInput input)
    {
        if (input.PassingPercent is not (>= 1 and <= 100))
        {
            return "The passing score must be between 1 and 100.";
        }

        var episodes = input.Episodes?.Count ?? 0;
        return input.MinimumEpisodes is { } minimum && (minimum < 1 || minimum > episodes)
            ? $"Episodes to pass for the overall prizes must be between 1 and {episodes}."
            : null;
    }

    private static string? Prizes(IReadOnlyList<Prize?>? prizes)
    {
        if (prizes is null)
        {
            return null;
        }

        return prizes.Count > MaxPrizes
            ? $"There can be at most {MaxPrizes} prizes."
            : prizes.Select((prize, i) => OnePrize(prize, i + 1)).FirstOrDefault(e => e is not null);
    }

    private static string? OnePrize(Prize? prize, int number)
    {
        if (!Fits(prize?.Label, MaxPrizeLabel))
        {
            return $"Prize {number}: type the prize, up to {MaxPrizeLabel} characters.";
        }

        return prize!.Winners is null or (>= 1 and <= MaxWinners) ? null : $"Prize {number}: the number of winners must be between 1 and {MaxWinners}.";
    }

    private static string? Countries(IReadOnlyList<string?>? countries) =>
        countries is null ? null
        : countries.Any(c => c is null) ? "excluded_countries must be a list of country names"
        : countries.Count > MaxCountries ? $"There can be at most {MaxCountries} excluded countries."
        : countries.Select(c => Optional(c, MaxCountry, "An excluded country")).FirstOrDefault(e => e is not null);

    private static Result<IReadOnlyList<CompetitionEpisode>> Episodes(string kind, IReadOnlyList<EpisodeInput?>? sent, DateTimeOffset? ends)
    {
        var most = kind == Competition.Grand ? 1 : QuizSettings.MaxEpisodes;
        if (kind == Competition.Mega && sent?.Count > most)
        {
            return Result.Fail<IReadOnlyList<CompetitionEpisode>>($"A Mega quiz can have at most {most} episodes.");
        }

        if (sent is null || sent.Count < 1 || sent.Count > most || sent.Any(e => e is null))
        {
            return Result.Fail<IReadOnlyList<CompetitionEpisode>>(
                kind == Competition.Grand ? "episodes: a Grand quiz has exactly one" : $"episodes must be 1 to {most}");
        }

        var episodes = new List<CompetitionEpisode>();
        foreach (var (input, index) in sent.Select((e, i) => (e!, i)))
        {
            var start = Time(input.StartsAt, $"episodes[{index}].starts_at");
            var late = kind == Competition.Grand ? "The quiz must start before it ends." : $"Episode {index + 1} must start before the winner announcement.";
            var error = start.Error ?? (start.Value >= ends ? late : null);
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
