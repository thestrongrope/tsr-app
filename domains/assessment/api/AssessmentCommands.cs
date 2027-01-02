using System.Text.Json;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api;

/// <summary>
/// The commands assessment publishes to other domains (domains/CLAUDE.md rule 3): public static methods that write assessment's tables on the caller's own transaction, and the two
/// that a member's AI app drafts MCQ translations with, which commit each draft at once. Plain parameters, no public records.
/// </summary>
public static class AssessmentCommands
{
    /// <summary>Does the member hold either MCQ permission now (an editor's or a reviewer's)?</summary>
    public static async Task<bool> MayTranslateAsync(Permissions permissions, Caller caller, CancellationToken ct) =>
        await McqAccess.RightsAsync(permissions, caller, ct) is not null;

    /// <summary>
    /// At most 5 MCQs the member may draft in this language (<c>ur</c> or <c>gu</c>), as the JSON the AI app gets: {mcqs, terms, total, nextOffset}.
    /// <paramref name="subject"/> is part of an English subject. Count is the number of MCQs in the answer.
    /// </summary>
    public static Task<(string Answer, int Count)> FindMcqsToTranslateAsync(
        NpgsqlDataSource source, Permissions permissions, Caller caller, string language, string? subject, int offset, CancellationToken ct) =>
        McqDrafts.FindAsync(source, permissions, caller, language, subject, offset, ct);

    /// <summary>
    /// Saves up to 5 drafts an AI app made, each on its own: {saved, results: [{id, saved, fault}]}; Count is the number saved. Refusal is set, and nothing is
    /// saved, when <paramref name="drafts"/> is not 1 to 5 of {id, version, englishVersion, lesson, name, questions}. It can only save drafts.
    /// </summary>
    public static Task<(string? Refusal, string Answer, int Count)> SaveMcqDraftsAsync(
        NpgsqlDataSource source, Permissions permissions, Caller caller, string language, JsonElement drafts, string app, TimeProvider clock, CancellationToken ct) =>
        McqDrafts.SaveAsync(source, permissions, caller, McqLanguage.Of(language)!, drafts, app, clock, ct);

    /// <summary>
    /// PHP's extra-student link, the quiz step (studentlink.php MOVES and <c>deleteItem</c> for kind quiz, :296-302): deletes <paramref name="fromToken"/>'s submissions and responses for the quizzes in
    /// <paramref name="dropFromQuizIds"/> and <paramref name="toToken"/>'s for those in <paramref name="dropToQuizIds"/> (the losing side of each conflict), then moves every row left from <paramref name="fromToken"/>
    /// to <paramref name="toToken"/>, submissions first. Takes no quiz lock, as PHP takes none. Run inside the caller's transaction.
    /// </summary>
    public static async Task MoveQuizRecordsAsync(
        DbTx tx, int fromToken, int toToken, IReadOnlyCollection<int> dropFromQuizIds, IReadOnlyCollection<int> dropToQuizIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(dropFromQuizIds);
        ArgumentNullException.ThrowIfNull(dropToQuizIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fromToken);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(toToken);
        int[] dropFrom = [.. dropFromQuizIds];
        int[] dropTo = [.. dropToQuizIds];
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_submissions where token = {fromToken} and spot_quiz_id = any({dropFrom})", ct);
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_responses where token = {fromToken} and spot_quiz_id = any({dropFrom})", ct);
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_submissions where token = {toToken} and spot_quiz_id = any({dropTo})", ct);
        await tx.ExecuteAsync($"delete from assessment.spot_quiz_responses where token = {toToken} and spot_quiz_id = any({dropTo})", ct);
        await tx.ExecuteAsync($"update assessment.spot_quiz_submissions set token = {toToken} where token = {fromToken}", ct);
        await tx.ExecuteAsync($"update assessment.spot_quiz_responses set token = {toToken} where token = {fromToken}", ct);
        await MoveCompetitionRecordsAsync(tx, fromToken, toToken, ct);
    }

    /// <summary>
    /// Account deletion, the quiz step: every winner row of <paramref name="token"/>, replaced ones too, loses its name and city and keeps the number. Entries, scores, the left out rows and invitations hold only
    /// the number and stay. Run inside the caller's transaction.
    /// </summary>
    public static async Task EraseWinnerDetailsAsync(DbTx tx, int token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(token);
        await tx.ExecuteAsync($"update assessment.competition_winners set name = '', city = '' where token = {token}", ct);
    }

    /// <summary>A quiz of our own: the entries, winners, left out rows and invitations follow the kept number. Where both entered an episode, or both are on a quiz's list, the kept number's row stays.</summary>
    private static async Task MoveCompetitionRecordsAsync(DbTx tx, int fromToken, int toToken, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"delete from assessment.competition_entries where token = {fromToken} and episode_id in (select episode_id from assessment.competition_entries where token = {toToken})", ct);
        await tx.ExecuteAsync($"update assessment.competition_entries set token = {toToken} where token = {fromToken}", ct);
        await tx.ExecuteAsync($"update assessment.competition_winners set token = {toToken} where token = {fromToken}", ct);
        await tx.ExecuteAsync(
            $"delete from assessment.competition_left_out where token = {fromToken} and competition_id in (select competition_id from assessment.competition_left_out where token = {toToken})", ct);
        await tx.ExecuteAsync($"update assessment.competition_left_out set token = {toToken} where token = {fromToken}", ct);
        await tx.ExecuteAsync(
            $"delete from assessment.competition_invited where token = {fromToken} and competition_id in (select competition_id from assessment.competition_invited where token = {toToken})", ct);
        await tx.ExecuteAsync($"update assessment.competition_invited set token = {toToken} where token = {fromToken}", ct);
    }
}
