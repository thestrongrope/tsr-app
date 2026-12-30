using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionQuestions;

// Slice: GET /admin/competitions/{id}/episodes/{number}/questions -> the episode's questions with their ids, their correct options and the number of entries; PUT {version, confirm_entries, questions} -> save them: one sent with its id
// is kept, one without is new, one left out goes. Contract: spec/api.yaml.
// THE ANSWER KEY: this slice and a member's own result are the only places that send it; it is in no log, event or error text.
// Order: quiz:admin (401, 403), body (413, 422), the checks of domain/Competition.cs (422), the quiz and the episode (404), the version (409), the ids (422), and with entries, or once the live quiz's episode has started: a question added, an option removed or an option moved to another place (409); with entries,
// a change without confirm_entries (409). A removed question or another correct option scores every entry again; winners already drawn stay. One transaction with the quiz row locked, so no entry is made meanwhile.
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
        var entries = await CompetitionEntryStore.CountAsync(tx, episode.Id.Value, ct);
        return Results.Json(new QuestionsBody(episode.Number, quiz!.Version, questions, entries), AssessmentJson.Competitions.QuestionsBody);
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

        return await ReplaceAsync(source, clock, (id, number), input, questions.Value!, caller!.Token, ct);
    }

    private static async Task<IResult> ReplaceAsync(
        NpgsqlDataSource source, TimeProvider clock, (string Id, string Number) at, QuestionsInput input, IReadOnlyList<CompetitionQuestion> questions, int token, CancellationToken ct)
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

        if (quiz!.Version != input.Version)
        {
            return CompetitionStore.Changed();
        }

        var episodeId = episode!.Id!.Value;
        var before = await CompetitionStore.QuestionsAsync(tx, episodeId, ct);
        var entries = await CompetitionEntryStore.CountAsync(tx, episodeId, ct);
        // An episode that has no question yet is answered by nobody, even after its start: its questions may still be added.
        var answering = entries > 0 || (before.Count > 0 && quiz.State == Competition.Live && episode.StartsAt <= clock.GetUtcNow());
        if (Refusal(before, questions, answering, entries, input.ConfirmEntries) is { } refused)
        {
            return refused;
        }

        await CompetitionStore.SaveQuestionsAsync(tx, episodeId, questions, ct);
        if (entries > 0 && ScoresChange(before, questions))
        {
            await CompetitionEntryStore.RescoreAsync(tx, episodeId, ct);
        }

        await CompetitionStore.TouchAsync(tx, quiz.Id, token, clock, ct);
        await CompetitionStore.EventAsync(tx, quiz.Id, "questions_saved", clock, ct);
        var saved = await CompetitionStore.QuestionsAsync(tx, episodeId, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new QuestionsBody(episode.Number, quiz.Version + 1, saved, entries), AssessmentJson.Competitions.QuestionsBody);
    }

    private static IResult? Refusal(IReadOnlyList<CompetitionQuestion> before, IReadOnlyList<CompetitionQuestion> sent, bool answering, int entries, bool confirmed)
    {
        var stored = before.ToDictionary(q => q.Id!.Value);
        int[] kept = [.. sent.Select(q => q.Id).OfType<int>()];
        if (kept.Distinct().Count() != kept.Length || kept.Any(id => !stored.ContainsKey(id)))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "questions: one of them is not a question of this episode, or is listed twice");
        }

        if (!answering || Same(before, sent))
        {
            return null;
        }

        if (kept.Length < sent.Count)
        {
            return Conflict("Members are already answering this quiz, so a question cannot be added.");
        }

        if (sent.Any(q => q.Options!.Count < stored[q.Id!.Value].Options!.Count))
        {
            return Conflict("Members are already answering this quiz, so an option cannot be removed. You can add one at the end.");
        }

        if (sent.Any(q => Moved(stored[q.Id!.Value].Options!, q.Options!)))
        {
            return Conflict("Members are already answering this quiz, so an option cannot be moved. Correct its text where it stands, or add one at the end.");
        }

        var many = entries == 1 ? "1 entry" : string.Create(CultureInfo.InvariantCulture, $"{entries} entries");
        return confirmed || entries == 0 ? null : Conflict($"This quiz has {many}. Confirm that you want to change its questions.");
    }

    // Entries store an answer as the option's place, so a text that was there before must not turn up at another one.
    private static bool Moved(IReadOnlyList<string> before, IReadOnlyList<string> sent) =>
        before.Where((text, place) => sent[place] != text && sent.Contains(text)).Any();

    private static IResult Conflict(string detail) => Problem.Detail(StatusCodes.Status409Conflict, detail);

    private static bool Same(IReadOnlyList<CompetitionQuestion> before, IReadOnlyList<CompetitionQuestion> sent) =>
        before.Count == sent.Count
        && before.Zip(sent).All(p => p.First.Id == p.Second.Id && p.First.Text == p.Second.Text && p.First.CorrectOption == p.Second.CorrectOption && p.First.Options!.SequenceEqual(p.Second.Options!));

    private static bool ScoresChange(IReadOnlyList<CompetitionQuestion> before, IReadOnlyList<CompetitionQuestion> sent)
    {
        var correct = sent.Where(q => q.Id is not null).ToDictionary(q => q.Id!.Value, q => q.CorrectOption);
        return before.Any(q => !correct.TryGetValue(q.Id!.Value, out var now) || now != q.CorrectOption);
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
