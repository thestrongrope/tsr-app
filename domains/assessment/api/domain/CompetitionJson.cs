using System.Text.Json.Serialization;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The body of a create.</summary>
internal sealed record NewCompetitionInput(string? Kind);

/// <summary>An episode as answered.</summary>
internal sealed record EpisodeBody(int Id, int Number, string? StartsAt, int QuestionCount);

/// <summary>A quiz as answered to create, read, save and copy: its settings, its episodes (no question, no answer) and what it still lacks. Times are in India time.</summary>
internal sealed record CompetitionBody(
    int Id,
    string Kind,
    string Title,
    string Series,
    string? WinnersFrameUrl,
    string? RegistrationAt,
    string? EndsAt,
    string? LeavesHomeAt,
    int PassingPercent,
    IReadOnlyList<Prize> Prizes,
    IReadOnlyList<string> ExcludedCountries,
    int? MinimumEpisodes,
    int RecentWinnerEpisodes,
    string RulesText,
    string State,
    int Version,
    IReadOnlyList<EpisodeBody> Episodes,
    IReadOnlyList<string> Missing,
    string? BannerUrl)
{
    public static CompetitionBody From(StoredCompetition stored)
    {
        var quiz = stored.Settings;
        return new CompetitionBody(
            stored.Id,
            quiz.Kind,
            quiz.Title,
            quiz.Series,
            quiz.WinnersFrameUrl,
            InIndia(quiz.RegistrationAt),
            InIndia(quiz.EndsAt),
            InIndia(quiz.LeavesHomeAt),
            quiz.PassingPercent,
            quiz.Prizes,
            quiz.ExcludedCountries,
            quiz.MinimumEpisodes,
            quiz.RecentWinnerEpisodes,
            quiz.RulesText,
            stored.State,
            stored.Version,
            [.. stored.Episodes.Select(e => new EpisodeBody(e.Id!.Value, e.Number, InIndia(e.StartsAt), e.QuestionCount))],
            CompetitionReadiness.Missing(quiz, stored.Episodes),
            stored.BannerUrl);
    }

    public static string? InIndia(DateTimeOffset? time) => time is { } at ? QuizAdmin.Stamp(at.ToOffset(QuizAdmin.WallOffset)) : null;
}

/// <summary>One quiz in the list.</summary>
internal sealed record CompetitionItem(int Id, string Kind, string Title, string Series, string State, string? EndsAt, string? Warning = null);

/// <summary>A page of the list, newest first.</summary>
internal sealed record CompetitionPage(
    int Total,
    long Page,
    [property: JsonPropertyName("pageSize")] int PageSize,
    [property: JsonPropertyName("hasNext")] bool HasNext,
    IReadOnlyList<CompetitionItem> Items);

/// <summary>One episode's questions with their correct options: only for a quiz admin.</summary>
internal sealed record QuestionsBody(int Number, int Version, IReadOnlyList<CompetitionQuestion> Questions, int Entries);
