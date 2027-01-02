using Tsr.Shared.Api;

namespace Tsr.Assessment.Api;

/// <summary>
/// The commands assessment publishes to other domains (domains/CLAUDE.md rule 3): public static methods that write assessment's tables on the caller's own transaction. Plain parameters, no public records.
/// </summary>
public static class AssessmentCommands
{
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
