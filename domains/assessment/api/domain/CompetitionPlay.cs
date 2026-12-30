using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

internal sealed record EntryAnswer(int? QuestionId, int? Option);

internal sealed record EntryInput(IReadOnlyList<EntryAnswer?>? Answers);

/// <summary>Taking part in one episode (pure): whether it is open, who is excluded, what an entry holds and whether it passes.</summary>
internal static class CompetitionPlay
{
    public const string Upcoming = "upcoming";
    public const string NotReady = "not_ready";
    public const string Open = "open";
    public const string Closed = "closed";
    public const string Entered = "entered";
    public const string Excluded = "excluded";

    private const int MaxAnswers = 200;

    public static string Phase(DateTimeOffset? start, DateTimeOffset? end, int questions, DateTimeOffset now, bool entriesClosed = false)
    {
        if (entriesClosed || now >= end)
        {
            return Closed;
        }

        if (start is null || now < start || end is null)
        {
            return Upcoming;
        }

        return questions == 0 ? NotReady : Open;
    }

    public static bool IsExcluded(IReadOnlyList<string> excluded, string? country) =>
        country is not null && excluded.Contains(country.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Taking part needs both in the profile.</summary>
    public static bool HasNameAndCountry(string? name, string? country) => !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(country);

    /// <summary>The option chosen for each of the episode's questions that was answered; an unknown question is ignored.</summary>
    public static Result<Dictionary<int, int>> Choices(IReadOnlyList<EntryAnswer?>? sent, IReadOnlyList<CompetitionQuestion> questions)
    {
        if (sent is null || sent.Count > MaxAnswers || sent.Any(a => a?.QuestionId is null || a.Option is null))
        {
            return Result.Fail<Dictionary<int, int>>("answers: give a list with the question and the option of each answer");
        }

        if (sent.Select(a => a!.QuestionId).Distinct().Count() != sent.Count)
        {
            return Result.Fail<Dictionary<int, int>>("answers: a question is answered twice");
        }

        var options = questions.ToDictionary(q => q.Id!.Value, q => q.Options!.Count);
        var chosen = new Dictionary<int, int>();
        foreach (var answer in sent)
        {
            if (!options.TryGetValue(answer!.QuestionId!.Value, out var count))
            {
                continue;
            }

            if (answer.Option < 1 || answer.Option > count)
            {
                return Result.Fail<Dictionary<int, int>>("answers: one of the options does not exist");
            }

            chosen[answer.QuestionId.Value] = answer.Option!.Value;
        }

        return Result.Ok(chosen);
    }

    public static int Correct(IReadOnlyDictionary<int, int> choices, IReadOnlyList<CompetitionQuestion> questions) =>
        questions.Count(q => choices.TryGetValue(q.Id!.Value, out var chosen) && chosen == q.CorrectOption);

    public static bool Passes(int correct, int questions, int percent) => questions > 0 && correct * 100 >= percent * questions;

    public static int PassCount(int questions, int percent) => ((percent * questions) + 99) / 100;
}
