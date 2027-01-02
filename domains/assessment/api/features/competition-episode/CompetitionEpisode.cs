using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.CompetitionEpisodes;

// Slice: GET /competitions/{id} -> the quiz's episodes as the signed-in member sees them; GET /competitions/{id}/episodes/{number} -> the episode as they see it (state upcoming|not_ready|open|entered|closed|excluded, whether they can win, the questions only while open, their result once entered);
// POST .../entry {answers:[{question_id, option}]} -> their one entry, scored, with the same view. Contract: spec/api.yaml.
// A correct option is sent only to a member who has entered (domain/CompetitionPlay.cs). A quiz in testing is seen by quiz admins and the members invited to it (domain/CompetitionStanding.cs); anyone else gets the 404 of an unknown quiz.
// Order of an entry: sign-in, body (413, 422), the quiz (404), an entry already made (answered with it, also after the end), excluded country or a profile without a name or country (403), not opened, without questions or closed (by its end or by a quiz admin, 409), the answers (422), answers of which none is of this episode (the episodes were renumbered, 409). The quiz row is shared-locked, so no admin save
// falls between the checks and the insert. Event assessment.competition_entered {competitionId, episode, token}, never an answer or a score.

internal static class CompetitionEpisodeSlice
{
    private sealed record Request(StoredCompetition Quiz, CompetitionEpisode Episode, int Token, Profile Profile)
    {
        /// <summary>Why this member may not enter, or null: an excluded country, else a profile without a name or a country.</summary>
        public string? Barred
        {
            get
            {
                if (CompetitionPlay.IsExcluded(Quiz.Settings.ExcludedCountries, Profile.Country))
                {
                    return CompetitionRules.ExcludedFrom(Profile.Country);
                }

                return CompetitionPlay.HasNameAndCountry(Profile.Name, Profile.Country) ? null : CompetitionRules.ProfileIncomplete;
            }
        }
    }

    public static IEndpointRouteBuilder MapCompetitionEpisode(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/competitions/{id}", OverviewAsync).RequireMember(createsMember: true);
        routes.MapGet("/competitions/{id}/episodes/{number}", ReadAsync).RequireMember(createsMember: true);
        routes.MapPost("/competitions/{id}/episodes/{number}/entry", EnterAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> OverviewAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller()!;
        var viewer = new Viewer(caller.Token, await CompetitionStanding.IsQuizAdminAsync(permissions, caller, ct));
        await using var tx = await source.BeginAsync(ct);
        var quiz = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionStanding.VisibleAsync(tx, number, viewer, ct) : null;
        if (quiz is null || quiz.Episodes.Count == 0)
        {
            return Refusals.QuizNotFound();
        }

        var member = await RequestAsync(tx, quiz, quiz.Episodes[0], caller.Token, ct);
        var now = clock.GetUtcNow();
        var leftOut = (await CompetitionStanding.LeftOutAsync(tx, quiz, clock, ct)).GetValueOrDefault(caller.Token);
        var entries = await CompetitionEntryStore.OfMemberAsync(tx, quiz.Id, caller.Token, ct);
        var episodes = new List<OverviewEpisode>();
        foreach (var episode in quiz.Episodes)
        {
            var entry = entries.GetValueOrDefault(episode.Id!.Value);
            episodes.Add(new OverviewEpisode(
                episode.Number,
                CompetitionBody.InIndia(episode.StartsAt),
                State(entry, member with { Episode = episode }, now),
                entry?.Correct,
                entry?.Questions,
                entry is null ? null : CompetitionPlay.Passes(entry.Correct, entry.Questions, quiz.Settings.PassingPercent)));
        }

        var view = new OverviewView(
            quiz.Id,
            quiz.Settings.Kind,
            quiz.Settings.Title,
            CompetitionBody.InIndia(quiz.Settings.EndsAt),
            CompetitionBody.InIndia(now)!,
            member.Barred is null && leftOut is null,
            Reason(member, leftOut),
            quiz.BannerUrl,
            episodes.Count(e => e.Passed == true),
            quiz.Settings.Kind == Competition.Mega ? CompetitionMegaReport.Minimum(quiz) : null,
            episodes.Count(e => e.State is CompetitionPlay.Upcoming or CompetitionPlay.NotReady or CompetitionPlay.Open),
            episodes,
            await CompetitionEntryStore.AnyPublishedAsync(tx, quiz.Id, ct));
        return Results.Json(view, AssessmentJson.Competitions.OverviewView);
    }

    private static async Task<IResult> ReadAsync(
        string id, string number, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller()!;
        var viewer = new Viewer(caller.Token, await CompetitionStanding.IsQuizAdminAsync(permissions, caller, ct));
        await using var tx = await source.BeginAsync(ct);
        var request = await FindAsync(tx, (id, number), caller.Token, viewer, ct);
        return request is null ? Refusals.QuizNotFound() : await ViewAsync(tx, request, clock, ct);
    }

    private static async Task<IResult> EnterAsync(
        string id, string number, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller()!;
        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.EntryInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var viewer = new Viewer(caller.Token, await CompetitionStanding.IsQuizAdminAsync(permissions, caller, ct));
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var quizId) || await CompetitionStore.ShareAsync(tx, quizId, ct) is null
            || await FindAsync(tx, (id, number), caller.Token, viewer, ct) is not { } request)
        {
            return Refusals.QuizNotFound();
        }

        if (await CompetitionEntryStore.FindAsync(tx, request.Episode.Id!.Value, request.Token, ct) is null)
        {
            if (await RecordAsync(tx, request, input!, clock, ct) is { } refused)
            {
                return refused;
            }
        }

        var view = await ViewAsync(tx, request, clock, ct);
        await tx.CommitAsync(ct);
        return view;
    }

    private static async Task<IResult?> RecordAsync(DbTx tx, Request request, EntryInput input, TimeProvider clock, CancellationToken ct)
    {
        if (request.Barred is { } barred)
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, barred);
        }

        var now = clock.GetUtcNow();
        var phase = Phase(request, now);
        if (phase != CompetitionPlay.Open)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, NotOpen(phase));
        }

        var episodeId = request.Episode.Id!.Value;
        var questions = await CompetitionStore.QuestionsAsync(tx, episodeId, ct);
        var choices = CompetitionPlay.Choices(input.Answers, questions);
        if (!choices.IsSuccess)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, choices.Error!);
        }

        // Answers that all belong elsewhere: an earlier episode was removed, so this number is now another episode.
        if (choices.Value!.Count == 0 && input.Answers!.Count > 0)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "The episodes of this quiz have changed. Open the quiz again.");
        }

        var entry = new StoredEntry(choices.Value!, CompetitionPlay.Correct(choices.Value!, questions), questions.Count);
        if (await CompetitionEntryStore.InsertAsync(tx, episodeId, request.Token, entry, now, ct))
        {
            await CompetitionEntryStore.EnteredEventAsync(tx, new CompetitionEntered(request.Quiz.Id, request.Episode.Number, request.Token), clock, ct);
        }

        return null;
    }

    private static async Task<Request?> FindAsync(DbTx tx, (string Id, string Number) at, int token, Viewer viewer, CancellationToken ct)
    {
        if (!int.TryParse(at.Id, CultureInfo.InvariantCulture, out var id) || !int.TryParse(at.Number, CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        var quiz = await CompetitionStanding.VisibleAsync(tx, id, viewer, ct);
        var episode = quiz?.Episodes.FirstOrDefault(e => e.Number == number);
        if (episode is null)
        {
            return null;
        }

        return await RequestAsync(tx, quiz!, episode, token, ct);
    }

    private static async Task<Request> RequestAsync(DbTx tx, StoredCompetition quiz, CompetitionEpisode episode, int token, CancellationToken ct)
    {
        var profiles = await CompetitionEntryStore.ProfilesAsync(tx, [token], ct);
        return new Request(quiz, episode, token, profiles.GetValueOrDefault(token) ?? new Profile(string.Empty, string.Empty, string.Empty));
    }

    private static string Phase(Request request, DateTimeOffset now) =>
        CompetitionPlay.Phase(request.Episode.StartsAt, request.Quiz.Settings.EndsAt, request.Episode.QuestionCount, now, request.Quiz.EntriesClosed);

    private static string NotOpen(string phase) => phase switch
    {
        CompetitionPlay.Closed => "This quiz has closed.",
        CompetitionPlay.NotReady => "The questions of this episode are not ready yet.",
        _ => "This quiz has not opened yet.",
    };

    private static async Task<IResult> ViewAsync(DbTx tx, Request request, TimeProvider clock, CancellationToken ct)
    {
        var (quiz, episode) = (request.Quiz, request.Episode);
        var now = clock.GetUtcNow();
        var entry = await CompetitionEntryStore.FindAsync(tx, episode.Id!.Value, request.Token, ct);
        var leftOut = (await CompetitionStanding.LeftOutAsync(tx, quiz, clock, ct)).GetValueOrDefault(request.Token);
        var state = State(entry, request, now);
        IReadOnlyList<CompetitionQuestion> questions = state is CompetitionPlay.Open or CompetitionPlay.Entered
            ? await CompetitionStore.QuestionsAsync(tx, episode.Id.Value, ct)
            : [];
        var view = new EpisodeView(
            quiz.Id,
            episode.Number,
            quiz.Settings.Title,
            CompetitionBody.InIndia(episode.StartsAt),
            CompetitionBody.InIndia(quiz.Settings.EndsAt),
            CompetitionBody.InIndia(now)!,
            state,
            request.Barred is null && leftOut is null,
            Reason(request, leftOut),
            state == CompetitionPlay.Open ? [.. questions.Select(q => new QuestionView(q.Id!.Value, q.Text!, [.. q.Options!.Select(o => o!)]))] : null,
            entry is null ? null : Result(entry, questions, quiz.Settings.PassingPercent),
            quiz.BannerUrl,
            quiz.Settings.Kind,
            await CompetitionEntryStore.AnyPublishedAsync(tx, quiz.Id, ct));
        return Results.Json(view, AssessmentJson.Competitions.EpisodeView);
    }

    private static string State(StoredEntry? entry, Request request, DateTimeOffset now)
    {
        if (entry is not null)
        {
            return CompetitionPlay.Entered;
        }

        return request.Barred is not null ? CompetitionPlay.Excluded : Phase(request, now);
    }

    private static string? Reason(Request request, string? leftOut)
    {
        if (request.Barred is { } barred)
        {
            return barred;
        }

        return leftOut switch
        {
            CompetitionStanding.RecentWinner => CompetitionRules.WonRecently,
            CompetitionStanding.ByHand => CompetitionRules.LeftOutByHand,
            _ => null,
        };
    }

    private static ResultView Result(StoredEntry entry, IReadOnlyList<CompetitionQuestion> questions, int passingPercent) =>
        new(
            entry.Correct,
            entry.Questions,
            CompetitionPlay.Passes(entry.Correct, entry.Questions, passingPercent),
            [.. questions.Select(q => new AnswerView(
                q.Id!.Value, q.Text!, [.. q.Options!.Select(o => o!)], entry.Answers.TryGetValue(q.Id.Value, out var chosen) ? chosen : null, q.CorrectOption!.Value))]);
}
