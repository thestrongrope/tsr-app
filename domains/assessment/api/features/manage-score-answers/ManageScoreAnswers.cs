using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.ManageScoreAnswers;

// Slice: GET /mcq/manage/{quiz_id}/scores/{token} -> one student's answers to the quiz beside the correct answers; {quiz, student, total, answered, correct, percent, responses}. Contract: spec/api.yaml. New route (PHP has none).
// Order: caller (401), quiz found (404 "Quiz not found"), its class active (404 "Class not found"), mcqs:manage on the class (403), then the read; no answer by that student (or a token that is not a member) is 404 "No attempt found".
// Exposes: the student's name and token and the answer key as they answered it (the same fields as the student's own result, domain/QuizResult.cs). Never the mobile number or email.

internal static class ManageScoreAnswersSlice
{
    internal sealed record QuizWire(int Id, string Name, string? Topic, string ClassCode);

    internal sealed record AnswerStudent(long Token, string Name);

    internal sealed record Body(QuizWire Quiz, AnswerStudent Student, int Total, int Answered, int Correct, object Percent, IReadOnlyList<QuizResult.Detail> Responses);

    public static IEndpointRouteBuilder MapManageScoreAnswers(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/mcq/manage/{quiz_id}/scores/{token}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string quiz_id, string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var (quiz, refusal) = await ManageAccess.ResolveQuizAsync(source, PhpValue.IntOfText(quiz_id), ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!await ManageAccess.CanAsync(permissions, caller, "mcqs:manage", quiz!.ClassId, ct))
        {
            return ManageAccess.NotPermitted();
        }

        var studentToken = PhpValue.IntOfText(token);
        var details = await QuizAnswers.ReadAsync(source, quiz.Id, studentToken, ct);
        var name = details.Count == 0 ? null : await NameAsync(source, studentToken, ct);
        if (name is null)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "No attempt found");
        }

        var total = await QuizAccess.CountQuestionsAsync(source, quiz.Id, ct);
        var result = QuizResult.Of(total, details);
        var body = new Body(
            new QuizWire(quiz.Id, quiz.Name ?? string.Empty, quiz.Topic, quiz.ClassCode ?? string.Empty),
            new AnswerStudent(studentToken, PhpText.HtmlDecode(name)),
            result.Total, result.Answered, result.Correct, result.Percent, result.Responses);
        return Results.Json(body, AssessmentJson.Answers.ManageScoreAnswers);
    }

    private static async Task<string?> NameAsync(NpgsqlDataSource source, long token, CancellationToken ct)
    {
        var names = await source.ListAsync(
            $"""select coalesce(name::text, '') as "Name" from membership.v_members where token = {token} limit 1""",
            row => row.Text("Name"),
            ct);
        return names.Count == 0 ? null : names[0];
    }
}
