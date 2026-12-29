namespace Tsr.Assessment.Api.Domain;

/// <summary>The body of Make live and Back to testing: the state wanted and the version the quiz was read at.</summary>
internal sealed record StateInput(string? State, int? Version);

/// <summary>The body of a draw: replace the winners, or fill the places that have none.</summary>
internal sealed record DrawInput(bool Again);

internal sealed record LeftOutInput(bool? LeftOut);

/// <summary>A question as a member sees it before entering: no correct option.</summary>
internal sealed record QuestionView(int Id, string Text, IReadOnlyList<string> Options);

/// <summary>A question as a member sees it once entered.</summary>
internal sealed record AnswerView(int Id, string Text, IReadOnlyList<string> Options, int? YourOption, int CorrectOption);

internal sealed record ResultView(int Correct, int Questions, bool Passed, IReadOnlyList<AnswerView> Answers);

/// <summary>An episode as one member sees it. <paramref name="Reason"/> says why they cannot win or cannot enter.</summary>
internal sealed record EpisodeView(
    int CompetitionId,
    int Episode,
    string Title,
    string? StartsAt,
    string? EndsAt,
    string ServerTime,
    string State,
    bool CanWin,
    string? Reason,
    IReadOnlyList<QuestionView>? Questions,
    ResultView? Result,
    string? BannerUrl);

/// <summary>The answer of an upload or a removal: the banner's address now, or null.</summary>
internal sealed record BannerBody(string? BannerUrl);

internal sealed record RunWinner(int Place, int Token, string Name, string City, bool Passes);

internal sealed record RunPrize(int Prize, string Label, int Count, IReadOnlyList<RunWinner> Winners);

internal sealed record RunLeftOut(int Token, string Name, string Reason);

/// <summary>What a quiz admin sees of a running quiz.</summary>
internal sealed record RunBody(
    int Id,
    string Kind,
    string State,
    int Version,
    string? EndsAt,
    int Entries,
    int Passed,
    int CanWin,
    bool DrawOffered,
    bool CanReset,
    int Undrawn,
    int NoLongerPass,
    string? Message,
    IReadOnlyList<RunPrize> Prizes,
    IReadOnlyList<RunLeftOut> LeftOut);
