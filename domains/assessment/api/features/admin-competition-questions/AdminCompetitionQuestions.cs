using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionQuestions;

// Slice: GET /admin/competitions/{id}/episodes/{number}/questions -> the episode's questions with their correct options; PUT {version, questions} -> replace them all. Contract: spec/api.yaml.
// THE ANSWER KEY: only this slice sends it, after quiz:admin; it is in no log, event or error text.
// Order: quiz:admin (401, 403), body (413, 422), the checks of domain/Competition.cs (422), the quiz and the episode (404), the version (409). One transaction with the quiz row locked.
// Event assessment.competition_changed {competitionId, action: questions_saved}.

internal static class AdminCompetitionQuestionsSlice
{
    private const string Route = "/admin/competitions/{id}/episodes/{number}/questions";

    public static IEndpointRouteBuilder MapAdminCompetitionQuestions(this IEndpointRouteBuilder routes)
    {
        routes.MapGet(Route, ReadAsync).RequireMember(createsMember: true);
        routes.MapPut(Route, SaveAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ReadAsync(string id, string number, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        var (quiz, episode, missing) = await FindAsync(tx, id, number, ct);
        if (missing is not null)
        {
            return missing;
        }

        var questions = await CompetitionStore.QuestionsAsync(tx, episode!.Id!.Value, ct);
        return Results.Json(new QuestionsBody(episode.Number, quiz!.Version, questions), AssessmentJson.Competitions.QuestionsBody);
    }

    private static async Task<IResult> SaveAsync(
        string id, string number, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.QuestionsInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var questions = CompetitionCheck.Questions(input!.Questions);
        if (input.Version is null || !questions.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, questions.Error ?? "version is required");
        }

        return await ReplaceAsync(source, clock, (id, number), input.Version.Value, questions.Value!, caller!.Token, ct);
    }

    private static async Task<IResult> ReplaceAsync(
        NpgsqlDataSource source, TimeProvider clock, (string Id, string Number) at, int version, IReadOnlyList<CompetitionQuestion> questions, int token, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        if (int.TryParse(at.Id, CultureInfo.InvariantCulture, out var id))
        {
            await CompetitionStore.LockAsync(tx, id, ct);
        }

        var (quiz, episode, missing) = await FindAsync(tx, at.Id, at.Number, ct);
        if (missing is not null)
        {
            return missing;
        }

        if (quiz!.Version != version)
        {
            return CompetitionStore.Changed();
        }

        await CompetitionStore.ReplaceQuestionsAsync(tx, episode!.Id!.Value, questions, ct);
        await CompetitionStore.TouchAsync(tx, quiz.Id, token, clock, ct);
        await CompetitionStore.EventAsync(tx, quiz.Id, "questions_saved", clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new QuestionsBody(episode.Number, version + 1, questions), AssessmentJson.Competitions.QuestionsBody);
    }

    private static async Task<(StoredCompetition? Quiz, CompetitionEpisode? Episode, IResult? Missing)> FindAsync(DbTx tx, string id, string number, CancellationToken ct)
    {
        var quiz = int.TryParse(id, CultureInfo.InvariantCulture, out var quizId) ? await CompetitionStore.FindAsync(tx, quizId, ct) : null;
        if (quiz is null)
        {
            return (null, null, Refusals.QuizNotFound());
        }

        var episode = int.TryParse(number, CultureInfo.InvariantCulture, out var episodeNumber) ? quiz.Episodes.FirstOrDefault(e => e.Number == episodeNumber) : null;
        return episode is null ? (quiz, null, Problem.Detail(StatusCodes.Status404NotFound, "Episode not found")) : (quiz, episode, null);
    }
}
