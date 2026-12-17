using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>One member's answers to one quiz as <see cref="QuizResult.Detail"/> rows, for the member's own result and for a teacher reading a student's answers. At most 5000 (a quiz has one answer per question).</summary>
internal static class QuizAnswers
{
    private const int MaxAnswers = 5000;

    private sealed record Row(int QuestionId, string? QuestionText, string? SelectedText, string? CorrectText, int? IsCorrect);

    public static async Task<IReadOnlyList<QuizResult.Detail>> ReadAsync(NpgsqlDataSource source, long quizId, long token, CancellationToken ct)
    {
        var rows = await source.ListAsync(
            $"""
                select r.spot_quiz_question_id as "QuestionId", q.question::text as "QuestionText", r.response::text as "SelectedText",
                       r.correct_response::text as "CorrectText", r.is_correct::int as "IsCorrect"
                from assessment.spot_quiz_responses r
                left join assessment.spot_quiz_questions q on q.id = r.spot_quiz_question_id
                where r.spot_quiz_id = {quizId} and r.token = {token}
                order by r.spot_quiz_question_id
                limit {MaxAnswers}
                """,
            row => new Row(row.Int("QuestionId"), row.TextOrNull("QuestionText"), row.TextOrNull("SelectedText"), row.TextOrNull("CorrectText"), row.IntOrNull("IsCorrect")),
            ct);
        return rows
            .Select(r => new QuizResult.Detail(
                r.QuestionId, QuizResult.TextOrNull(r.QuestionText), 0, QuizResult.TextOrNull(r.SelectedText), QuizResult.TextOrNull(r.CorrectText), r.IsCorrect ?? 0))
            .ToList();
    }
}
