using System.Globalization;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>
/// A quiz of our own as GET /quiz/info answers it: the same fields as a Google Grand quiz, so an installed app shows it and its button opens <c>/quiz/{id}/1</c>, plus <c>competition_id</c> and <c>rules_url</c>.
/// A quiz of our own has one fixed look: no colour and no banner is sent to <see cref="QuizInfoBody"/>, so it answers its own default colours and a null banner.
/// </summary>
internal static class CompetitionHome
{
    /// <summary>The quiz in <paramref name="state"/> that is on Home now (from the day registration opens until it leaves Home, else until it ends), the one ending first; null when none is.</summary>
    public static async Task<StoredCompetition?> CurrentAsync(DbTx tx, string state, DateTimeOffset now, CancellationToken ct)
    {
        var id = await tx.ScalarAsync<int>(
            $"""
            select c.id from assessment.competitions c
            where c.kind = 'grand' and c.state = {state}::citext and c.registration_at <= {now} and {now} < coalesce(c.leaves_home_at, c.ends_at) and c.ends_at is not null
              and exists (select 1 from assessment.competition_episodes p where p.competition_id = c.id and p.starts_at is not null)
            order by c.ends_at, c.id limit 1
            """,
            ct);
        return id is { } found ? await CompetitionStore.FindAsync(tx, found, ct) : null;
    }

    /// <summary>The answer. <paramref name="appBase"/> is the app's web address, empty when none is configured: then there is no address to open.</summary>
    public static JsonObject Answer(StoredCompetition quiz, string appBase, TimeProvider clock, InfoCaller? caller)
    {
        var settings = quiz.Settings;
        var start = quiz.Episodes[0].StartsAt!.Value;
        var values = new JsonObject
        {
            ["mode"] = quiz.State == Competition.Live ? "Live" : "UAT",
            ["quiz_type"] = Competition.Grand,
            ["quiz_title"] = settings.Title,
            ["quiz_series"] = settings.Series,
            ["quiz_date"] = CompetitionRules.When(start),
            ["quiz_registration"] = Wall(settings.RegistrationAt!.Value),
            ["quiz_stop"] = Wall(settings.LeavesHomeAt ?? settings.EndsAt!.Value),
            ["link_template"] = appBase + "/quiz/{QUIZ_ID}/1",
            ["episodes"] = new JsonObject
            {
                ["1"] = new JsonObject
                {
                    ["start"] = Wall(start),
                    ["stop"] = Wall(settings.EndsAt!.Value),
                    ["form_id"] = appBase.Length > 0 ? quiz.Id.ToString(CultureInfo.InvariantCulture) : null,
                },
            },
        };
        var answer = QuizInfoBody.Build(new QuizSettings(values), clock, caller);
        if (answer["type"] is null)
        {
            return answer;
        }

        answer["competition_id"] = quiz.Id;
        answer["rules_url"] = appBase.Length > 0 ? $"{appBase}/quiz/{quiz.Id}/rules" : null;
        answer["admin_url"] = null;
        var starts = $"The quiz starts on {CompetitionRules.When(start)} (India time).";
        answer["message"] = answer["status"]!.GetValue<string>() switch
        {
            "registered" => "You are registered. " + starts,
            "upcoming" => "Sign in to register. " + starts,
            _ => answer["message"]?.GetValue<string>(),
        };
        if (caller?.CanTakePart == false)
        {
            answer["message"] = CompetitionPlay.HasNameAndCountry(caller.Name, caller.Country)
                ? CompetitionRules.ExcludedFrom(caller.Country!)
                : CompetitionRules.ProfileIncomplete;
        }

        return answer;
    }

    private static string Wall(DateTimeOffset time) => time.ToOffset(QuizAdmin.WallOffset).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
