using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>The payload of <c>assessment.quiz_state_changed</c>: <c>{"action":"..."}</c>.</summary>
internal sealed record QuizStateChanged(string Action);

/// <summary>The payload of <c>assessment.competition_changed</c>: the quiz and what was done, never a question or an answer.</summary>
internal sealed record CompetitionChanged(int CompetitionId, string Action);

/// <summary>The payload of <c>assessment.competition_entered</c>: who entered what, never an answer or a score.</summary>
internal sealed record CompetitionEntered(int CompetitionId, int Episode, int Token);

/// <summary>The wire shape of a refused submission: <c>{"detail":{"missing":[...],"extra":[...]}}</c> (question ids).</summary>
internal sealed record AnswerMismatch(AnswerMismatch.Ids Detail)
{
    internal sealed record Ids(IReadOnlyList<long> Missing, IReadOnlyList<long> Extra);
}

/// <summary>The criteria text of a quiz announcement: type CLASS and the class id as the one text of the value list.</summary>
internal sealed record AnnounceCriteria(string Type, IReadOnlyList<string> Value);

/// <summary>
/// The source-generated serializer of this domain: answers, event payloads (camelCase as the reflection serializer's web defaults wrote them) and the Google Sheets wire records, so nothing is serialized by reflection.
/// </summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(QuizStateChanged))]
[JsonSerializable(typeof(AnnounceCriteria))]
[JsonSerializable(typeof(CompetitionChanged))]
[JsonSerializable(typeof(CompetitionEntered))]
[JsonSerializable(typeof(EntryInput))]
[JsonSerializable(typeof(StateInput))]
[JsonSerializable(typeof(DrawInput))]
[JsonSerializable(typeof(EntriesInput))]
[JsonSerializable(typeof(PublishInput))]
[JsonSerializable(typeof(LeftOutInput))]
[JsonSerializable(typeof(InvitedInput))]
[JsonSerializable(typeof(InviteMembers))]
[JsonSerializable(typeof(EpisodeView))]
[JsonSerializable(typeof(OverviewView))]
[JsonSerializable(typeof(RulesBody))]
[JsonSerializable(typeof(RunBody))]
[JsonSerializable(typeof(WinnersBody))]
[JsonSerializable(typeof(Dictionary<int, int>), TypeInfoPropertyName = "EntryAnswers")]
[JsonSerializable(typeof(NewCompetitionInput))]
[JsonSerializable(typeof(CompetitionInput))]
[JsonSerializable(typeof(QuestionsInput))]
[JsonSerializable(typeof(CompetitionBody))]
[JsonSerializable(typeof(PictureBody))]
[JsonSerializable(typeof(ThemeInput))]
[JsonSerializable(typeof(ThemeBody))]
[JsonSerializable(typeof(ThemeList))]
[JsonSerializable(typeof(PickThemeInput))]
[JsonSerializable(typeof(CompetitionPage))]
[JsonSerializable(typeof(QuestionsBody))]
[JsonSerializable(typeof(IReadOnlyList<Prize>))]
[JsonSerializable(typeof(Features.ManageDeactivate.ManageDeactivateSlice.QuizDeactivated))]
[JsonSerializable(typeof(Features.ManageCreate.ManageCreateSlice.QuizCreated), TypeInfoPropertyName = "QuizCreatedNew")]
[JsonSerializable(typeof(Features.ManageStandardCopy.ManageStandardCopySlice.QuizCreated), TypeInfoPropertyName = "QuizCreatedStandard")]
[JsonSerializable(typeof(Features.ManageCopy.ManageCopySlice.QuizCreated), TypeInfoPropertyName = "QuizCreatedCopy")]
[JsonSerializable(typeof(Features.ManageUpdate.ManageUpdateSlice.QuizUpdated))]
[JsonSerializable(typeof(Features.ManagePublish.ManagePublishSlice.QuizPublished))]
[JsonSerializable(typeof(Features.ManageOfflineSave.ManageOfflineSaveSlice.OfflineRecorded))]
[JsonSerializable(typeof(Features.QuizSubmit.QuizSubmitSlice.Answered))]
[JsonSerializable(typeof(McqUpdated))]
[JsonSerializable(typeof(IReadOnlyList<McqDraft>), TypeInfoPropertyName = "McqDraftList")]
[JsonSerializable(typeof(McqToTranslateAnswer))]
[JsonSerializable(typeof(McqDraftsAnswer))]
[JsonSerializable(typeof(IReadOnlyList<McqQuestion>), TypeInfoPropertyName = "IReadOnlyListMcqQuestion")]
[JsonSerializable(typeof(McqBefore))]
[JsonSerializable(typeof(Features.QuizDetail.QuizDetailSlice.Body), TypeInfoPropertyName = "QuizDetail")]
[JsonSerializable(typeof(Features.QuizQuestions.QuizQuestionsSlice.Body), TypeInfoPropertyName = "QuizQuestions")]
[JsonSerializable(typeof(Features.ClassQuizzes.ClassQuizzesSlice.Body), TypeInfoPropertyName = "ClassQuizzes")]
[JsonSerializable(typeof(Features.OpenQuizzes.OpenQuizzesSlice.Body), TypeInfoPropertyName = "OpenQuizzes")]
[JsonSerializable(typeof(Features.QuizByCode.QuizByCodeSlice.Body), TypeInfoPropertyName = "QuizByCode")]
[JsonSerializable(typeof(QuizResult.Body), TypeInfoPropertyName = "QuizResult")]
[JsonSerializable(typeof(AnswerMismatch))]
[JsonSerializable(typeof(List<Features.ClassMyScores.ClassMyScoresSlice.Item>), TypeInfoPropertyName = "ClassMyScores")]
[JsonSerializable(typeof(List<Features.ChildScores.ChildScoresSlice.Item>), TypeInfoPropertyName = "ChildScores")]
[JsonSerializable(typeof(Features.ManageList.ManageListSlice.Body), TypeInfoPropertyName = "ManageList")]
[JsonSerializable(typeof(Features.ManageDeactivate.ManageDeactivateSlice.Body), TypeInfoPropertyName = "ManageDeactivate")]
[JsonSerializable(typeof(Features.ManageStandard.ManageStandardSlice.Body), TypeInfoPropertyName = "ManageStandard")]
[JsonSerializable(typeof(IReadOnlyList<string>), TypeInfoPropertyName = "TextList")]
[JsonSerializable(typeof(Features.ManageQuiz.ManageQuizSlice.Body), TypeInfoPropertyName = "ManageQuiz")]
[JsonSerializable(typeof(Features.ManageUpdate.ManageUpdateSlice.Body), TypeInfoPropertyName = "ManageUpdate")]
[JsonSerializable(typeof(Features.ManageCreate.ManageCreateSlice.Body), TypeInfoPropertyName = "ManageCreate")]
[JsonSerializable(typeof(Features.ManageStandardCopy.ManageStandardCopySlice.Body), TypeInfoPropertyName = "ManageStandardCopy")]
[JsonSerializable(typeof(Features.ManageCopy.ManageCopySlice.Body), TypeInfoPropertyName = "ManageCopy")]
[JsonSerializable(typeof(Features.ManageOffline.ManageOfflineSlice.Body), TypeInfoPropertyName = "ManageOffline")]
[JsonSerializable(typeof(Features.ManageOfflineSave.ManageOfflineSaveSlice.Body), TypeInfoPropertyName = "ManageOfflineSave")]
[JsonSerializable(typeof(Features.ManageOfflineSave.ManageOfflineSaveSlice.Conflict))]
[JsonSerializable(typeof(Features.ManageScores.ManageScoresSlice.Body), TypeInfoPropertyName = "ManageScores")]
[JsonSerializable(typeof(Features.ManageScoreAnswers.ManageScoreAnswersSlice.Body), TypeInfoPropertyName = "ManageScoreAnswers")]
[JsonSerializable(typeof(Features.ManagePublish.ManagePublishSlice.Body), TypeInfoPropertyName = "ManagePublish")]
[JsonSerializable(typeof(List<Features.CopyClasses.CopyClassesSlice.Item>), TypeInfoPropertyName = "CopyClasses")]
[JsonSerializable(typeof(List<Features.CopyQuizzes.CopyQuizzesSlice.Item>), TypeInfoPropertyName = "CopyQuizzes")]
[JsonSerializable(typeof(Features.StandardMcqSets.StandardMcqSetsSlice.Body), TypeInfoPropertyName = "StandardMcqSets")]
[JsonSerializable(typeof(Features.StandardMcqSet.StandardMcqSetSlice.Body), TypeInfoPropertyName = "StandardMcqSet")]
[JsonSerializable(typeof(Features.StandardMcqSetCreate.StandardMcqSetCreateSlice.Body), TypeInfoPropertyName = "StandardMcqSetCreate")]
[JsonSerializable(typeof(Features.StandardMcqSetCreate.StandardMcqSetCreateSlice.Input), TypeInfoPropertyName = "McqCreateInput")]
[JsonSerializable(typeof(Features.StandardMcqTextSave.StandardMcqTextSaveSlice.Body), TypeInfoPropertyName = "StandardMcqTextState")]
[JsonSerializable(typeof(Features.StandardMcqTextSave.StandardMcqTextSaveSlice.Input), TypeInfoPropertyName = "McqSaveInput")]
[JsonSerializable(typeof(Features.StandardMcqTextApprove.StandardMcqTextApproveSlice.Body), TypeInfoPropertyName = "StandardMcqApproved")]
[JsonSerializable(typeof(Features.StandardMcqTextApprove.StandardMcqTextApproveSlice.Input), TypeInfoPropertyName = "McqApproveInput")]
[JsonSerializable(typeof(Features.StandardMcqTextWithdraw.StandardMcqTextWithdrawSlice.Body), TypeInfoPropertyName = "StandardMcqWithdrawn")]
[JsonSerializable(typeof(Features.StandardMcqTextWithdraw.StandardMcqTextWithdrawSlice.Input), TypeInfoPropertyName = "McqWithdrawInput")]
[JsonSerializable(typeof(Features.StandardMcqTextHistory.StandardMcqTextHistorySlice.Body), TypeInfoPropertyName = "StandardMcqHistory")]
[JsonSerializable(typeof(Features.StandardMcqPaste.StandardMcqPasteSlice.Body), TypeInfoPropertyName = "StandardMcqPaste")]
[JsonSerializable(typeof(Features.StandardMcqPaste.StandardMcqPasteSlice.Input), TypeInfoPropertyName = "McqPasteInput")]
[JsonSerializable(typeof(Features.StandardMcqAssign.StandardMcqAssignSlice.Input), TypeInfoPropertyName = "McqAssignInput")]
[JsonSerializable(typeof(Features.StandardMcqAssign.StandardMcqAssignSlice.Body), TypeInfoPropertyName = "StandardMcqAssigned")]
[JsonSerializable(typeof(Features.StandardMcqReviewers.StandardMcqReviewersSlice.Body), TypeInfoPropertyName = "StandardMcqReviewers")]
[JsonSerializable(typeof(Features.StandardMcqTerms.StandardMcqTermsSlice.Input), TypeInfoPropertyName = "McqTermInput")]
[JsonSerializable(typeof(Features.StandardMcqTerms.StandardMcqTermsSlice.Body), TypeInfoPropertyName = "StandardMcqTerms")]
[JsonSerializable(typeof(Features.StandardMcqTerms.StandardMcqTermsSlice.Saved), TypeInfoPropertyName = "StandardMcqTermSaved")]
[JsonSerializable(typeof(Features.MyMcqReviews.MyMcqReviewsSlice.Body), TypeInfoPropertyName = "MyMcqReviews")]
[JsonSerializable(typeof(Features.QuizQuestions.QuizQuestionsSlice.Item), TypeInfoPropertyName = "QuizQuestionsItem")]
[JsonSerializable(typeof(Features.ClassQuizzes.ClassQuizzesSlice.Item), TypeInfoPropertyName = "ClassQuizzesItem")]
[JsonSerializable(typeof(Features.OpenQuizzes.OpenQuizzesSlice.Item), TypeInfoPropertyName = "OpenQuizzesItem")]
[JsonSerializable(typeof(Features.ManageList.ManageListSlice.Item), TypeInfoPropertyName = "ManageListItem")]
[JsonSerializable(typeof(Features.ClassMyScores.ClassMyScoresSlice.Item), TypeInfoPropertyName = "ClassMyScoresItem")]
[JsonSerializable(typeof(Features.ChildScores.ChildScoresSlice.Item), TypeInfoPropertyName = "ChildScoresItem")]
[JsonSerializable(typeof(Features.CopyClasses.CopyClassesSlice.Item), TypeInfoPropertyName = "CopyClassesItem")]
[JsonSerializable(typeof(Features.CopyQuizzes.CopyQuizzesSlice.Item), TypeInfoPropertyName = "CopyQuizzesItem")]
[JsonSerializable(typeof(IReadOnlyList<Features.QuizQuestions.QuizQuestionsSlice.Item>), TypeInfoPropertyName = "QuizQuestionsItems")]
[JsonSerializable(typeof(IReadOnlyList<Features.ClassQuizzes.ClassQuizzesSlice.Item>), TypeInfoPropertyName = "ClassQuizzesItems")]
[JsonSerializable(typeof(IReadOnlyList<Features.OpenQuizzes.OpenQuizzesSlice.Item>), TypeInfoPropertyName = "OpenQuizzesItems")]
[JsonSerializable(typeof(IReadOnlyList<Features.ManageList.ManageListSlice.Item>), TypeInfoPropertyName = "ManageListItems")]
[JsonSerializable(typeof(Features.ManageOffline.ManageOfflineSlice.QuizWire), TypeInfoPropertyName = "ManageOfflineQuiz")]
[JsonSerializable(typeof(Features.ManageScores.ManageScoresSlice.QuizWire), TypeInfoPropertyName = "ManageScoresQuiz")]
[JsonSerializable(typeof(Features.ManageQuiz.ManageQuizSlice.QuestionWire), TypeInfoPropertyName = "ManageQuizQuestion")]
[JsonSerializable(typeof(IReadOnlyList<Features.ManageQuiz.ManageQuizSlice.QuestionWire>), TypeInfoPropertyName = "ManageQuizQuestions")]
[JsonSerializable(typeof(Features.ManageOffline.ManageOfflineSlice.QuestionWire), TypeInfoPropertyName = "ManageOfflineQuestion")]
[JsonSerializable(typeof(IReadOnlyList<Features.ManageOffline.ManageOfflineSlice.QuestionWire>), TypeInfoPropertyName = "ManageOfflineQuestions")]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(PhpFloat))]
[JsonSerializable(typeof(int))]
internal sealed partial class AssessmentJson : JsonSerializerContext
{
    /// <summary>
    /// For the answers: the host's own options (web defaults and the relaxed encoder ASP.NET Core's JSON options use, so '+' and non-ASCII text stay as written, not \uXXXX).
    /// <see cref="Default"/> (the default encoder) is for the events. <see cref="QuizResult.Body"/> holds its percent as <c>object</c>, so the two runtime types behind it (<see cref="PhpFloat"/> and <c>int</c>) are listed above.
    /// </summary>
    public static AssessmentJson Answers { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    /// <summary>The quiz competitions' requests, answers and jsonb columns: as <see cref="Answers"/>, with snake_case names.</summary>
    public static AssessmentJson Competitions { get; } = new(new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}
