using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.QuizInfo;

// Slice: GET /quiz/info -> the Grand/Mega quiz status the app's home banner reads, as the whole body. Public: callable signed out (the banner shows before sign-in); a valid Firebase bearer makes the caller the member, who then also gets the
// participation forms, is_superuser (quiz:admin) and can_take_part; an invalid or expired bearer, or one that names no member, is 401 "Authentication failed" (identity's optional sign-in, MemberRoute.Optional: it never creates a member).
// A quiz of our own (domain/CompetitionHome.cs) comes first when it is live and on Home, without a sheet read; else the Google quiz when it is not offline and not UAT; else, for a quiz admin or a member invited to it, ours in testing; else the Google answer.
// Contract: spec/api.yaml. PHP: api/quiz_info.php (not in PHP's mobile router; the app called the file directly). Order: 60 calls a minute per client address (429, before any sign-in check, as PHP); sign-in; the settings (domain/QuizSettingsRefresh.cs:
// a saved copy under 60 seconds old, else one read from the sheet; a busy lock, a failing or slow sheet serves the saved copy and no request tries the sheet again for 60 seconds: domain/SheetReadBackoff.cs); the body (domain/QuizInfoBody.cs). Always Cache-Control: no-store.
// Deviations: PHP's ?token= parameter is not read (a signed-in member is PHP's firebase+token); the 5-minute caches are gone; the 429 body is {"detail"} (PHP: {success, error}); the errors are {"detail"} too and the success body has no {success, data} wrapper;
// PHP's fallback banner (a file under the web images folder) is not ported: banner is the banner_url setting or null; a quiz admin does not bypass the 60 seconds and PHP's force_quiz_mode is not ported; the bearer is not recorded as a sign-in
// and a pending account deletion does not refuse it; dates or episodes that cannot be read answer offline (PHP: 500).

internal static class QuizInfoSlice
{
    private const int CallsPerMinute = 60;

    public static IEndpointRouteBuilder MapQuizInfo(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/quiz/info", HandleAsync).RequireMember(precheck: Limit, optional: true);
        return routes;
    }

    private static IResult? Limit(HttpContext context) =>
        context.RequestServices.GetRequiredService<MemberRateLimit>().Allow("quiz_info", ClientAddress.RateKey(context), CallsPerMinute, 60)
            ? null
            : Problem.Detail(StatusCodes.Status429TooManyRequests, "Too many requests. Please try again later.");

    private static async Task<IResult> HandleAsync(
        HttpContext context, NpgsqlDataSource source, Permissions permissions, ISheets sheets, IOptions<GoogleSheetsSettings> options, IConfiguration configuration, TimeProvider clock, SheetReadBackoff backoff, ILoggerFactory loggers, CancellationToken ct)
    {
        var caller = await CallerAsync(context, source, permissions, ct);
        context.Response.Headers.CacheControl = "no-store";
        var appBase = ShareLinks.Base(configuration);
        var ours = await OursAsync(source, Competition.Live, appBase, clock, caller, ct);
        if (ours is not null)
        {
            return Results.Json(ours, AssessmentJson.Answers.JsonObject);
        }

        var log = loggers.CreateLogger("Tsr.Assessment.Api.QuizInfo");
        var settings = await QuizSettingsRefresh.CurrentAsync(source, sheets, options.Value.QuizSettingsSheetId, clock, log, backoff, ct);
        var google = QuizInfoBody.Build(settings, clock, caller is null ? null : caller with { CanTakePart = QuizEligibility.CanTakePart(settings, caller.Token, caller.Country) });
        var shown = google["status"]!.GetValue<string>() != "offline" && settings.Str("mode") != "UAT";
        if (!shown && caller is not null)
        {
            google = await OursAsync(source, Competition.Testing, appBase, clock, caller, ct) ?? google;
        }

        return Results.Json(google, AssessmentJson.Answers.JsonObject);
    }

    private static async Task<JsonObject?> OursAsync(NpgsqlDataSource source, string state, string appBase, TimeProvider clock, InfoCaller? caller, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        var viewer = new Viewer(caller?.Token, caller?.IsSuperuser ?? false);
        if (await CompetitionHome.CurrentAsync(tx, state, viewer, clock.GetUtcNow(), ct) is not { } quiz)
        {
            return null;
        }

        var canTakePart = !CompetitionPlay.IsExcluded(quiz.Settings.ExcludedCountries, caller?.Country)
            && CompetitionPlay.HasNameAndCountry(caller?.Name, caller?.Country);
        var open = caller is not null && canTakePart && quiz.Settings.Kind == Competition.Mega ? await OpenAsync(tx, quiz, caller.Token, clock, ct) : [];
        var published = await CompetitionEntryStore.AnyPublishedAsync(tx, quiz.Id, ct);
        return CompetitionHome.Answer(quiz, appBase, clock, caller is null ? null : caller with { CanTakePart = canTakePart }, open, published);
    }

    /// <summary>The episodes of a Mega quiz this member can answer now.</summary>
    private static async Task<HashSet<int>> OpenAsync(DbTx tx, StoredCompetition quiz, int token, TimeProvider clock, CancellationToken ct)
    {
        var entries = await CompetitionEntryStore.OfMemberAsync(tx, quiz.Id, token, ct);
        var open = new HashSet<int>();
        foreach (var episode in quiz.Episodes)
        {
            var phase = CompetitionPlay.Phase(episode.StartsAt, quiz.Settings.EndsAt, episode.QuestionCount, clock.GetUtcNow(), quiz.EntriesClosed);
            if (phase == CompetitionPlay.Open && !entries.ContainsKey(episode.Id!.Value))
            {
                open.Add(episode.Number);
            }
        }

        return open;
    }

    /// <summary>Who asks, with their contact details; whether they can take part depends on the quiz that is answered.</summary>
    private static async Task<InfoCaller?> CallerAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return null;
        }

        var isSuperuser = await permissions.CanAsync(caller, "quiz:admin", AccessTarget.None, ct);
        var members = await source.ListAsync(
            $"""
            select m.name as "Name", u.email as "Email", m.city as "City", m.country as "Country", m.mobile as "Mobile"
            from membership.v_members m join identity.v_users u on u.id = m.user_id where m.token = {caller.Token}
            """,
            row => (Name: row.TextOrNull("Name"), Email: row.TextOrNull("Email"), City: row.TextOrNull("City"), Country: row.TextOrNull("Country"), Mobile: row.TextOrNull("Mobile")),
            ct);
        var member = members.Count == 0 ? default : members[0];
        return new InfoCaller(caller.Token, member.Name, isSuperuser, true)
        {
            Email = member.Email,
            City = member.City,
            Country = member.Country,
            Mobile = member.Mobile,
        };
    }
}
