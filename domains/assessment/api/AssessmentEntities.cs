namespace Tsr.Assessment.Api;

// One class per PHP table of this domain, columns in PHP's order. Class, level, language, topic and member ("token") references are plain integers.

/// <summary>A quiz a teacher publishes for a class (PHP <c>spot_quizzes</c>). <c>Code</c> is the unique code members enter.</summary>
internal sealed class SpotQuiz
{
    public int Id { get; set; }

    public string? Code { get; set; }

    public string? McqCode { get; set; }

    public int? LanguageId { get; set; }

    public int? LevelId { get; set; }

    public int? TopicId { get; set; }

    public int? SubjectId { get; set; }

    public int? LessonId { get; set; }

    public string? Name { get; set; }

    public int? ClassId { get; set; }

    public string? Topic { get; set; }

    public int? Session { get; set; }

    public short RestrictToClass { get; set; } = 1;

    /// <summary>The quiz this one was copied from, by a copy between classes; null for a quiz written by hand or taken from a standard MCQ. A plain number, not a foreign key: the original may be deleted later.</summary>
    public int? CopiedFrom { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public int? PublishedBy { get; set; }

    public DateTimeOffset? DeactivatedAt { get; set; }

    public int? DeactivatedBy { get; set; }

    public int? CreatedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? ModifiedBy { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }
}

/// <summary>A question of a spot quiz (PHP <c>spot_quiz_questions</c>). <c>Answer</c> is the number of the right option.</summary>
internal sealed class SpotQuizQuestion
{
    public int Id { get; set; }

    public int? SpotQuizId { get; set; }

    public bool? IsArabic { get; set; }

    public string? Question { get; set; }

    public string? Option1 { get; set; }

    public string? Option2 { get; set; }

    public string? Option3 { get; set; }

    public string? Option4 { get; set; }

    public string? Option5 { get; set; }

    public int? Answer { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public string? OptionDisplayOrder { get; set; }
}

/// <summary>A member's submission of a spot quiz (PHP <c>spot_quiz_submissions</c>).</summary>
internal sealed class SpotQuizSubmission
{
    public int Id { get; set; }

    public int? SpotQuizId { get; set; }

    public int? Token { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }
}

/// <summary>A member's answer to one question (PHP <c>spot_quiz_responses</c>); one per question and member. <c>IsCorrect</c> is PHP's tinyint flag.</summary>
internal sealed class SpotQuizResponse
{
    public int Id { get; set; }

    public int? SpotQuizId { get; set; }

    public int SpotQuizQuestionId { get; set; }

    public int? Token { get; set; }

    public string? Response { get; set; }

    public string CorrectResponse { get; set; } = string.Empty;

    public short? IsCorrect { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>A set of standard questions (PHP <c>standard_mcqs</c>), found by <c>Code</c>.</summary>
internal sealed class StandardMcq
{
    public int Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public int LanguageId { get; set; }

    public int LevelId { get; set; }

    public string Topic { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Lesson { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int? SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? CreatedBy { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }

    public int? ModifiedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public int? DeletedBy { get; set; }
}

/// <summary>A question of a standard MCQ set (PHP <c>standard_mcq_questions</c>), tied to its set by <c>McqCode</c>.</summary>
internal sealed class StandardMcqQuestion
{
    public int Id { get; set; }

    public string McqCode { get; set; } = string.Empty;

    public string Question { get; set; } = string.Empty;

    public string Answer { get; set; } = string.Empty;

    public string Option1 { get; set; } = string.Empty;

    public string? Option2 { get; set; }

    public string? Option3 { get; set; }

    public string? ReasonOption1 { get; set; }

    public string? ReasonOption2 { get; set; }

    public string? ReasonOption3 { get; set; }

    public int? SortOrder { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? CreatedBy { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }

    public int? ModifiedBy { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public int? DeletedBy { get; set; }
}

/// <summary>A yearly quiz competition (PHP <c>quiz_campaigns</c>): its registration and quiz windows. The dates are PHP's <c>datetime</c>, read as UTC.</summary>
internal sealed class QuizCampaign
{
    public int Id { get; set; }

    public string? Name { get; set; }

    public int? Year { get; set; }

    public DateTimeOffset? RegistrationsStart { get; set; }

    public DateTimeOffset? RegistrationsEnd { get; set; }

    public DateTimeOffset? QuizStart { get; set; }

    public DateTimeOffset? QuizDisabled { get; set; }

    public DateTimeOffset? QuizEnd { get; set; }

    public int? Outof { get; set; }

    public int? Active { get; set; }
}

/// <summary>
/// One document of the quiz competition's state (replaces PHP's JSON files under state/): <c>settings</c> (the settings sheet read), <c>participants</c>, <c>quiz_day</c>, <c>timestamps</c>, <c>scoreboard</c>, <c>winners</c>,
/// and <c>winners_replaced</c> (the append-only record of replaced winners). The documents keep PHP's JSON shape. Member data lives here and in the responses PHP returns, never in logs or events.
/// </summary>
internal sealed class QuizState
{
    public string Name { get; set; } = string.Empty;

    public string Document { get; set; } = "null";

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A member's registration for the old quiz competition (PHP <c>quiz_registrations</c>). <c>UserId</c> is read as an identity user id, as PHP's link reads it.</summary>
internal sealed class QuizRegistration
{
    public int Id { get; set; }

    public int? CampaignId { get; set; }

    public int? UserId { get; set; }

    public DateTimeOffset? RegistrationDate { get; set; }

    public DateTimeOffset? ResponseDate { get; set; }

    public int? Score { get; set; }
}

/// <summary>An answer in the old quiz competition (PHP <c>quiz_responses</c>), not the spot quiz's <c>spot_quiz_responses</c>. <c>UserId</c> is read as an identity user id.</summary>
internal sealed class QuizResponse
{
    public int Id { get; set; }

    public int? QuizId { get; set; }

    public int? UserId { get; set; }

    public int? QuestionId { get; set; }

    public int? Answer { get; set; }

    public int? Score { get; set; }
}

/// <summary>A quiz competition of our own (not on Google). <c>Kind</c> is <c>grand</c> or <c>mega</c>; <c>Prizes</c> is JSON; <c>State</c> is <c>testing</c> or <c>live</c>; <c>AnnouncedAt</c> is when members were told of it; <c>Version</c> counts the saves.</summary>
internal sealed class CompetitionRow
{
    public int Id { get; set; }

    public string Kind { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string Series { get; set; } = string.Empty;

    public DateTimeOffset? RegistrationAt { get; set; }

    public DateTimeOffset? EndsAt { get; set; }

    public DateTimeOffset? LeavesHomeAt { get; set; }

    public int PassingPercent { get; set; }

    public string Prizes { get; set; } = "[]";

    public string[] ExcludedCountries { get; set; } = [];

    public int? MinimumEpisodes { get; set; }

    public int RecentWinnerEpisodes { get; set; }

    public string RulesText { get; set; } = string.Empty;

    public DateTimeOffset? AnnouncedAt { get; set; }

    /// <summary>When a quiz admin closed all entries; null while they are open.</summary>
    public DateTimeOffset? EntriesClosedAt { get; set; }

    public string State { get; set; } = "testing";

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int CreatedBy { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public int UpdatedBy { get; set; }
}

/// <summary>An episode of a quiz competition, numbered from 1.</summary>
internal sealed class CompetitionEpisodeRow
{
    public int Id { get; set; }

    public int CompetitionId { get; set; }

    public int Number { get; set; }

    public DateTimeOffset? StartsAt { get; set; }

    /// <summary>The start the quiz admins were last warned about, because the episode had no question the day before it.</summary>
    public DateTimeOffset? WarnedFor { get; set; }
}

/// <summary>A question of an episode. <c>Options</c> is a JSON list; <c>CorrectOption</c> counts from 1.</summary>
internal sealed class CompetitionQuestionRow
{
    public int Id { get; set; }

    public int EpisodeId { get; set; }

    public int Position { get; set; }

    public string Text { get; set; } = string.Empty;

    public string Options { get; set; } = "[]";

    public int CorrectOption { get; set; }
}

/// <summary>A member's one entry of an episode: the option chosen for each question id (JSON), and the score.</summary>
internal sealed class CompetitionEntryRow
{
    public int Id { get; set; }

    public int EpisodeId { get; set; }

    public int Token { get; set; }

    public string Answers { get; set; } = "{}";

    public int Correct { get; set; }

    public int Questions { get; set; }

    public DateTimeOffset EnteredAt { get; set; }
}

/// <summary>A winner drawn; a replaced one stays, with when and by whom.</summary>
internal sealed class CompetitionWinnerRow
{
    public int Id { get; set; }

    public int CompetitionId { get; set; }

    public int? EpisodeId { get; set; }

    public int Prize { get; set; }

    public int Place { get; set; }

    public int Token { get; set; }

    public string Name { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    public DateTimeOffset DrawnAt { get; set; }

    public int DrawnBy { get; set; }

    public DateTimeOffset? ReplacedAt { get; set; }

    public int? ReplacedBy { get; set; }

    /// <summary>When a quiz admin published this winner; null until then. Only published winners are on the public page.</summary>
    public DateTimeOffset? PublishedAt { get; set; }

    /// <summary>The prize's name when it was drawn: the prizes may be edited afterwards.</summary>
    public string PrizeLabel { get; set; } = string.Empty;
}

/// <summary>A member a quiz admin added to a quiz's left out list, or took off it (<c>LeftOut</c> false).</summary>
internal sealed class CompetitionLeftOutRow
{
    public int CompetitionId { get; set; }

    public int Token { get; set; }

    public bool LeftOut { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    public int ChangedBy { get; set; }
}

/// <summary>A member a quiz admin invited to try a quiz in testing.</summary>
internal sealed class CompetitionInvitedRow
{
    public int CompetitionId { get; set; }

    public int Token { get; set; }

    public DateTimeOffset InvitedAt { get; set; }

    public int InvitedBy { get; set; }
}

/// <summary>A picture of a quiz of our own (<c>Slot</c> is <c>banner</c> or <c>frame</c>), apart from the quiz so that no read of it loads the bytes.</summary>
internal sealed class CompetitionPictureRow
{
    public int CompetitionId { get; set; }

    public required string Slot { get; set; }

    public required string Key { get; set; }

    public required string ContentType { get; set; }

    public required byte[] Image { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    public int ChangedBy { get; set; }
}

/// <summary>A quiz theme: what a quiz that picks it takes a copy of. <c>Version</c> counts the saves.</summary>
internal sealed class CompetitionThemeRow
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string RulesText { get; set; } = string.Empty;

    public int Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public int UpdatedBy { get; set; }
}

/// <summary>A picture of a theme, as <see cref="CompetitionPictureRow"/> is of a quiz.</summary>
internal sealed class CompetitionThemePictureRow
{
    public int ThemeId { get; set; }

    public required string Slot { get; set; }

    public required string Key { get; set; }

    public required string ContentType { get; set; }

    public required byte[] Image { get; set; }

    public DateTimeOffset ChangedAt { get; set; }

    public int ChangedBy { get; set; }
}

internal sealed class McqSetRow
{
    public int Id { get; set; }

    public string CodeTail { get; set; } = string.Empty;

    public int[] Levels { get; set; } = [];

    public int SortOrder { get; set; }
}

internal sealed class McqTextRow
{
    public int SetId { get; set; }

    public string Language { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string Topic { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Lesson { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Questions { get; set; } = "[]";

    public string State { get; set; } = string.Empty;

    public int Version { get; set; }

    public bool ByAi { get; set; }

    public int? ApprovedBy { get; set; }

    public DateTimeOffset? ApprovedAt { get; set; }

    public int? AssignedTo { get; set; }

    public DateTimeOffset? AssignedAt { get; set; }

    public int? EnglishVersion { get; set; }
}

internal sealed class McqTextHistoryRow
{
    public long Id { get; set; }

    public int SetId { get; set; }

    public string Language { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public int ByToken { get; set; }

    public DateTimeOffset At { get; set; }

    public string? Before { get; set; }
}

internal sealed class McqArchiveRow
{
    public string Code { get; set; } = string.Empty;

    public int LevelId { get; set; }

    public string Headings { get; set; } = "[]";

    public string Questions { get; set; } = "[]";

    public int? Covers { get; set; }

    public DateTimeOffset? ArchivedAt { get; set; }
}

internal sealed class McqAssignmentRow
{
    public int SetId { get; set; }

    public string Language { get; set; } = string.Empty;

    public int Token { get; set; }

    public int AssignedBy { get; set; }

    public DateTimeOffset AssignedAt { get; set; }
}

internal sealed class McqTermRow
{
    public string Language { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string English { get; set; } = string.Empty;

    public string Text { get; set; } = string.Empty;

    public int ChangedBy { get; set; }

    public DateTimeOffset ChangedAt { get; set; }
}
