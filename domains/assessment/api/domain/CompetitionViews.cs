namespace Tsr.Assessment.Api.Domain;

/// <summary>The body of Make live and Back to testing: the state wanted and the version the quiz was read at.</summary>
internal sealed record StateInput(string? State, int? Version);

/// <summary>The body of a draw: replace the winners, or fill the places that have none. A Mega quiz has three draws: <c>daily</c> (also when none is named), <c>mega</c> and <c>mega_student</c>.</summary>
internal sealed record DrawInput(bool Again, string? Kind = null);

/// <summary>The body of Close all entries (<c>open</c> false) and Open entries again.</summary>
internal sealed record EntriesInput(bool? Open, int? Version);

/// <summary>Publishing: the <c>latest_winner</c> of the run report the admin checked.</summary>
internal sealed record PublishInput(int? LatestWinner);

internal sealed record LeftOutInput(bool? LeftOut);

internal sealed record InvitedInput(bool? Invited);

/// <summary>The answer of the search for members to invite.</summary>
internal sealed record InviteMembers(IReadOnlyList<InviteMember> Members);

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
    string? BannerUrl,
    string Kind,
    bool WinnersPublished);

/// <summary>One episode on a member's list of them; the score only once entered.</summary>
internal sealed record OverviewEpisode(int Number, string? StartsAt, string State, int? Correct, int? Questions, bool? Passed);

/// <summary>A quiz's episodes as one member sees them: how many they passed, how many the overall prizes need (null for a Grand quiz) and how many they can still answer.</summary>
internal sealed record OverviewView(
    int Id,
    string Kind,
    string Title,
    string? EndsAt,
    string ServerTime,
    bool CanWin,
    string? Reason,
    string? BannerUrl,
    int Passed,
    int? Minimum,
    int CanAnswer,
    IReadOnlyList<OverviewEpisode> Episodes,
    bool WinnersPublished);

/// <summary>The answer of an upload or a removal: the picture's address now, or null.</summary>
internal sealed record PictureBody(string? Url);

internal sealed record RunWinner(int Place, int Token, string Name, string City, bool Passes);

internal sealed record RunPrize(int Prize, string Label, int Count, IReadOnlyList<RunWinner> Winners);

internal sealed record RunLeftOut(int Token, string Name, string Reason);

/// <summary>One episode of a Mega quiz as a quiz admin sees it.</summary>
internal sealed record RunEpisode(int Number, string? StartsAt, int Questions, int Entries, int Passed, IReadOnlyList<RunWinner> Winners);

/// <summary>What a quiz admin sees of a running quiz. A Grand quiz's winners are under <c>prizes</c>; a Mega quiz's daily ones under <c>episodes</c>, its overall ones under <c>mega</c> and <c>mega_student</c>.</summary>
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
    IReadOnlyList<RunLeftOut> LeftOut,
    IReadOnlyList<InviteMember> Invited,
    bool EntriesClosed,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<RunEpisode> Episodes,
    RunWinner? Mega,
    RunWinner? MegaStudent,
    string? Shortage,
    int? AgainEpisode,
    bool OverallOffered,
    int Unpublished,
    int LatestWinner);
