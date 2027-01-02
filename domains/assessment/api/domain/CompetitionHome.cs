using System.Globalization;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// A quiz of our own as GET /quiz/info answers it: the same fields as a Google quiz of its kind, so an installed app shows it and its button opens <c>/quiz/{id}/{episode}</c>, plus <c>competition_id</c>, <c>rules_url</c> and, once winners are published, <c>winners_url</c>.
/// A Mega quiz sends a form only for an episode the caller can answer now; each episode is "live" until the next one starts, the last until the announcement. Closed entries read as ended, with no form.
/// A quiz of our own has one fixed look: no colour and no banner is sent to <see cref="QuizInfoBody"/>, so it answers its own default colours and a null banner.
/// </summary>
internal static class CompetitionHome
{
    /// <summary>
    /// The quiz in <paramref name="state"/> that is on Home now (from the day registration opens until it leaves Home, else until it ends) and whose first episode has a start, the one ending first; null when none is.
    /// A quiz in testing counts only for a quiz admin or a member invited to it, and comes back marked as a test.
    /// </summary>
    public static async Task<StoredCompetition?> CurrentAsync(DbTx tx, string state, Viewer viewer, DateTimeOffset now, CancellationToken ct)
    {
        var id = await tx.ScalarAsync<int>(
            $"""
            select c.id from assessment.competitions c
            where c.state = {state}::citext and c.registration_at <= {now} and {now} < coalesce(c.leaves_home_at, c.ends_at) and c.ends_at is not null
              and exists (select 1 from assessment.competition_episodes p where p.competition_id = c.id and p.number = 1 and p.starts_at is not null)
              and (c.state = 'live' or {viewer.QuizAdmin} or exists (select 1 from assessment.competition_invited i where i.competition_id = c.id and i.token = {viewer.Token}))
            order by c.ends_at, c.id limit 1
            """,
            ct);
        return id is { } found ? CompetitionStanding.Marked((await CompetitionStore.FindAsync(tx, found, ct))!) : null;
    }

    /// <summary>
    /// The answer. <paramref name="appBase"/> is the app's web address, empty when none is configured: then there is no address to open. <paramref name="open"/> are the numbers of a Mega quiz's episodes the caller can answer now.
    /// </summary>
    public static JsonObject Answer(StoredCompetition quiz, string appBase, TimeProvider clock, InfoCaller? caller, IReadOnlySet<int> open, bool published)
    {
        var settings = quiz.Settings;
        var mega = settings.Kind == Competition.Mega;
        var start = quiz.Episodes[0].StartsAt!.Value;
        var values = new JsonObject
        {
            ["mode"] = quiz.State == Competition.Live ? "Live" : "UAT",
            ["quiz_type"] = settings.Kind,
            ["quiz_title"] = settings.Title,
            ["quiz_series"] = settings.Series,
            ["quiz_date"] = CompetitionRules.When(start),
            ["quiz_registration"] = Wall(settings.RegistrationAt!.Value),
            ["quiz_stop"] = Wall(settings.LeavesHomeAt ?? settings.EndsAt!.Value),
            ["link_template"] = appBase + (mega ? "/quiz/" + quiz.Id.ToString(CultureInfo.InvariantCulture) + "/{QUIZ_ID}" : "/quiz/{QUIZ_ID}/1"),
            ["episodes"] = mega ? MegaEpisodes(quiz, appBase, open) : GrandEpisode(quiz, appBase),
        };
        if (mega)
        {
            values["total_quizzes"] = quiz.Episodes.Count(e => e.StartsAt is not null).ToString(CultureInfo.InvariantCulture);
        }

        // The quiz was found for this caller, so they see it also in testing.
        var answer = QuizInfoBody.Build(new QuizSettings(values), clock, caller is null ? null : caller with { SeesTests = true });
        if (answer["type"] is null)
        {
            return answer;
        }

        answer["competition_id"] = quiz.Id;
        answer["rules_url"] = appBase.Length > 0 ? $"{appBase}/quiz/{quiz.Id}/rules" : null;
        published = published && appBase.Length > 0;
        answer["winners_url"] = published ? $"{appBase}/quiz/{quiz.Id}/winners" : null;
        answer["admin_url"] = null;
        Message(answer, quiz, start, caller, clock, published ? new Uri(appBase).Host : null);
        return answer;
    }

    private static void Message(JsonObject answer, StoredCompetition quiz, DateTimeOffset start, InfoCaller? caller, TimeProvider clock, string? winnersOn)
    {
        var starts = $"The quiz starts on {CompetitionRules.When(start)} (India time).";
        answer["message"] = answer["status"]!.GetValue<string>() switch
        {
            "registered" => "You are registered. " + starts,
            "upcoming" => "Sign in to register. " + starts,
            _ => answer["message"]?.GetValue<string>(),
        };
        if (quiz.EntriesClosed)
        {
            (answer["status"], answer["message"]) = ("ended", "This quiz has closed.");
        }
        else if (CompetitionRun.HasEnded(quiz, clock))
        {
            (answer["status"], answer["message"]) = ("ended", winnersOn is null ? QuizInfoBody.EndedMessage : $"The quiz has ended. See the winners on {winnersOn}.");
        }
        else if (caller?.CanTakePart == false)
        {
            answer["message"] = CompetitionPlay.HasNameAndCountry(caller.Name, caller.Country)
                ? CompetitionRules.ExcludedFrom(caller.Country!)
                : CompetitionRules.ProfileIncomplete;
        }
    }

    private static JsonObject GrandEpisode(StoredCompetition quiz, string appBase) => new()
    {
        ["1"] = new JsonObject
        {
            ["start"] = Wall(quiz.Episodes[0].StartsAt!.Value),
            ["stop"] = Wall(quiz.Settings.EndsAt!.Value),
            ["form_id"] = appBase.Length > 0 && !quiz.EntriesClosed ? quiz.Id.ToString(CultureInfo.InvariantCulture) : null,
        },
    };

    private static JsonObject MegaEpisodes(StoredCompetition quiz, string appBase, IReadOnlySet<int> open)
    {
        var started = quiz.Episodes.Where(e => e.StartsAt is not null).ToList();
        var episodes = new JsonObject();
        foreach (var (episode, i) in started.Select((e, i) => (e, i)))
        {
            var number = episode.Number.ToString(CultureInfo.InvariantCulture);
            episodes[number] = new JsonObject
            {
                ["start"] = Wall(episode.StartsAt!.Value),
                ["stop"] = Wall(i + 1 < started.Count ? started[i + 1].StartsAt!.Value : quiz.Settings.EndsAt!.Value),
                ["form_id"] = appBase.Length > 0 && open.Contains(episode.Number) ? number : null,
            };
        }

        return episodes;
    }

    private static string Wall(DateTimeOffset time) => time.ToOffset(QuizAdmin.WallOffset).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
