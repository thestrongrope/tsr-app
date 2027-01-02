using System.Globalization;
using System.Text.Json.Nodes;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Who is asking: a signed-in member (token, name, whether they hold quiz:admin, whether the draw's rules let them take part), and the contact details that only prefill their own form. Signed out is null.</summary>
internal sealed record InfoCaller(int Token, string? Name, bool IsSuperuser, bool CanTakePart)
{
    /// <summary>Whether a quiz in testing is shown to them although they are no quiz admin: they are invited to it.</summary>
    public bool SeesTests { get; init; }

    public string? Email { get; init; }

    public string? City { get; init; }

    public string? Country { get; init; }

    public string? Mobile { get; init; }
}

/// <summary>
/// The body of GET /quiz/info (PHP api/quiz_info.php getQuizInfo, buildGrandQuizResponse, buildMegaQuizResponse, buildParticipationData), pure: the settings document, the clock and the caller in, the answer out.
/// PHP compares the wall clock (get_current_time adds the IST offset and keeps the UTC label) with the sheet's dates as plain numbers, so "now" is the IST wall time labelled +00:00 (<see cref="QuizAdmin.WallLabelledUtc"/>),
/// the sheet's dates are read as +00:00 unless they carry an offset, and every date is written as PHP's format('c'). A date PHP compares with null (no registration start, no quiz stop) behaves as PHP's comparison does.
/// A form is sent only to a member: taking part needs a sign-in (owner, 27 Dec 2026), and an installed app opens any form it is given.
/// From the quiz stop on (or without one) the answer is offline, as PHP's website (index_quiz.php) showed nothing then; PHP's quiz_info.php said "ended".
/// Deviations: a signed-out caller is never "registered" (see Registration); a live grand quiz also carries "episodes" (see Grand); a mega quiz sends an episode's form only when it may be opened, and names the latest started episode as the current one (see Mega); dates or episodes that cannot be read answer offline "Quiz settings not available" (PHP: a 500).
/// </summary>
internal static class QuizInfoBody
{
    internal const string EndedMessage = "The quiz has ended. Winners will be announced on our YouTube channel.";
    private const string SignInToTakePart = "Sign in to take part in the quiz.";
    private const string NotAvailable = "Quiz settings not available";
    private const string NoneActive = "No quiz is currently active";

    private sealed record Episode(int Number, DateTimeOffset Start, DateTimeOffset Stop, string? FormId);

    private sealed record Timeline(DateTimeOffset? RegistrationStart, DateTimeOffset? QuizStop, IReadOnlyList<Episode> Episodes);

    public static JsonObject Build(QuizSettings settings, TimeProvider clock, InfoCaller? caller)
    {
        if (settings.Values.Count == 0)
        {
            return Offline("No quiz is currently configured");
        }

        var mode = settings.Str("mode");
        if (!Filled(mode))
        {
            return Offline(NotAvailable);
        }

        if (QuizEligibility.AsciiLower(mode!) == "offline")
        {
            return Offline(NoneActive);
        }

        if (mode == "UAT" && caller is not ({ IsSuperuser: true } or { SeesTests: true }))
        {
            return Offline("Quiz is in testing mode");
        }

        var timeline = ReadTimeline(settings);
        if (timeline is null)
        {
            return Offline(NotAvailable);
        }

        var today = QuizAdmin.OverrideDate(settings) ?? QuizAdmin.WallLabelledUtc(clock);
        if (Reached(today, timeline.QuizStop))
        {
            // As PHP's website: nothing is shown from the quiz stop on. An installed app keeps an "ended" quiz on Home for two days after it.
            return Offline(NoneActive);
        }

        var answer = QuizEligibility.AsciiLower(settings.Str("quiz_type") ?? string.Empty) == "grand"
            ? Grand(settings, today, timeline, caller)
            : Mega(settings, today, timeline, caller);
        answer["can_take_part"] = caller?.CanTakePart ?? true;
        return answer;
    }

    private static JsonObject Offline(string message) => new() { ["status"] = "offline", ["message"] = message };

    /// <summary>PHP empty() on a setting: absent, "" and "0" are empty.</summary>
    private static bool Filled(string? text) => !string.IsNullOrEmpty(text) && text != "0";

    private static Timeline? ReadTimeline(QuizSettings settings)
    {
        var registration = OptionalDate(settings, "quiz_registration");
        var stop = OptionalDate(settings, "quiz_stop");
        if (registration is null || stop is null || settings.Values["episodes"] is not JsonObject { Count: > 0 } table)
        {
            return null;
        }

        var episodes = new List<Episode>();
        foreach (var (key, node) in table)
        {
            var start = QuizAdmin.ParseSettingsDate(QuizOverview.Text(node?["start"]));
            var end = QuizAdmin.ParseSettingsDate(QuizOverview.Text(node?["stop"]));
            if (start is null || end is null)
            {
                return null;
            }

            episodes.Add(new Episode((int)Math.Clamp(PhpValue.IntOfText(key), int.MinValue, int.MaxValue), start.Value, end.Value, QuizOverview.Text(node?["form_id"])));
        }

        return new Timeline(registration.Value.Date, stop.Value.Date, episodes);
    }

    /// <summary>A date setting that is empty is "no date" (a hit with a null date); one that is filled and unreadable is a failure (a miss).</summary>
    private static (bool Ok, DateTimeOffset? Date)? OptionalDate(QuizSettings settings, string key)
    {
        var text = settings.Str(key);
        if (!Filled(text))
        {
            return (true, null);
        }

        var date = QuizAdmin.ParseSettingsDate(text);
        return date is null ? null : (true, date);
    }

    /// <summary>PHP's <c>$today &gt;= $bound</c>, which is true when the bound is null.</summary>
    private static bool Reached(DateTimeOffset today, DateTimeOffset? bound) => bound is null || today >= bound;

    /// <summary>
    /// A live grand quiz also answers "episodes", a list of one: the installed apps read the form only there, never from "episode", and without it their button opens YouTube.
    /// Only while live, because the app offers the form of any episode it is given.
    /// </summary>
    private static JsonObject Grand(QuizSettings settings, DateTimeOffset today, Timeline timeline, InfoCaller? caller)
    {
        var episode = caller is null ? timeline.Episodes[0] with { FormId = null } : timeline.Episodes[0];
        var status = "upcoming";
        string? message = null;
        JsonNode? participation = null;
        JsonObject? liveList = null;
        if (today >= episode.Stop)
        {
            (status, message) = ("ended", EndedMessage);
        }
        else if (today >= episode.Start)
        {
            (status, message) = ("live", caller is null ? SignInToTakePart : "Quiz is now live! Click the link to participate.");
            participation = caller is null ? null : Participation(episode.FormId, settings, caller);
            liveList = new JsonObject { ["total"] = 1, ["current_day"] = 1, ["current_episode"] = 1, ["next_episode"] = null, ["list"] = new JsonArray(ListItem(episode with { Number = 1 }, status, participation?.DeepClone())) };
        }
        else if (Reached(today, timeline.RegistrationStart))
        {
            (status, message) = Registration(settings, caller);
        }

        var timing = new JsonObject
        {
            ["registration_start"] = Stamp(timeline.RegistrationStart),
            ["quiz_start"] = QuizAdmin.Stamp(episode.Start),
            ["quiz_end"] = QuizAdmin.Stamp(episode.Stop),
            ["quiz_stop"] = Stamp(timeline.QuizStop),
        };
        var episodeBody = new JsonObject
        {
            ["id"] = 1,
            ["start"] = QuizAdmin.Stamp(episode.Start),
            ["end"] = QuizAdmin.Stamp(episode.Stop),
            ["participation"] = participation,
            ["form_id"] = episode.FormId,
        };
        var answer = Assemble(settings, "grand", status, message, caller, timing, "episode", episodeBody);
        if (liveList is not null)
        {
            answer["episodes"] = liveList;
        }

        return answer;
    }

    private static string EpisodeStatus(Episode episode, DateTimeOffset today)
    {
        if (today >= episode.Stop)
        {
            return "ended";
        }

        return today >= episode.Start ? "live" : "upcoming";
    }

    private static JsonObject ListItem(Episode episode, string status, JsonNode? participation) => new JsonObject
    {
        ["id"] = episode.Number,
        ["number"] = episode.Number,
        ["status"] = status,
        ["is_accessible"] = status != "upcoming",
        ["start"] = QuizAdmin.Stamp(episode.Start),
        ["end"] = QuizAdmin.Stamp(episode.Stop),
        ["participation"] = participation,
        ["form_id"] = episode.FormId,
    };

    /// <summary>
    /// The installed apps' one button opens the form of current_episode, else of next_episode, else of the first in the list, and a form without its participation unfilled. So current_episode is the live episode or, between
    /// episodes and after the last, the one that started last (the website set that one in bold), and an episode carries its form only while it may be opened: started, and the caller signed in.
    /// </summary>
    private static JsonObject Mega(QuizSettings settings, DateTimeOffset today, Timeline timeline, InfoCaller? caller)
    {
        var list = new JsonArray();
        var currentDay = 0;
        int? currentEpisode = null;
        var currentRank = (Live: false, Start: DateTimeOffset.MinValue);
        int? nextEpisode = null;
        var nextStart = default(DateTimeOffset);
        DateTimeOffset? previousStart = null;
        foreach (var episode in timeline.Episodes)
        {
            previousStart ??= episode.Start;
            if (today >= episode.Start && episode.Start >= previousStart && timeline.QuizStop is { } stop && episode.Start <= stop)
            {
                currentDay = episode.Number;
            }

            previousStart = episode.Start;
            var status = EpisodeStatus(episode, today);
            if (status == "upcoming")
            {
                if (nextEpisode is null || episode.Start < nextStart)
                {
                    (nextEpisode, nextStart) = (episode.Number, episode.Start);
                }
            }
            else if (currentEpisode is null || (status == "live", episode.Start).CompareTo(currentRank) > 0)
            {
                (currentEpisode, currentRank) = (episode.Number, (status == "live", episode.Start));
            }

            var opens = status != "upcoming" && caller is not null;
            var participation = opens ? Participation(episode.FormId, settings, caller!) : null;
            list.Add((JsonNode)ListItem(opens ? episode : episode with { FormId = null }, status, participation));
        }

        var started = Reached(today, timeline.RegistrationStart);
        var (overall, message) = MegaStatus(settings, currentDay, started, caller);
        var timing = new JsonObject { ["registration_start"] = Stamp(timeline.RegistrationStart), ["quiz_stop"] = Stamp(timeline.QuizStop) };
        var total = settings.Str("total_quizzes") is null ? timeline.Episodes.Count : (int)Math.Clamp(settings.Int("total_quizzes"), int.MinValue, int.MaxValue);
        var episodes = new JsonObject { ["total"] = total, ["current_day"] = currentDay, ["current_episode"] = currentEpisode, ["next_episode"] = nextEpisode, ["list"] = list };
        return Assemble(settings, "mega", overall, message, caller, timing, "episodes", episodes);
    }

    private static (string Status, string? Message) MegaStatus(QuizSettings settings, int currentDay, bool started, InfoCaller? caller)
    {
        if (currentDay > 0)
        {
            return ("live", caller is null ? SignInToTakePart : "Quiz is ongoing! Check the episodes list for participation links.");
        }

        return started ? Registration(settings, caller) : ("upcoming", null);
    }

    /// <summary>Signing in is what registers a person, so only a member is "registered" (PHP said it to everyone, issue 472). The app titles "upcoming" as "Registration Open", in installed builds too.</summary>
    private static (string Status, string Message) Registration(QuizSettings settings, InfoCaller? caller)
    {
        var telecast = "The quiz will be telecast live from our YouTube channel on " + settings.Str("quiz_date");
        return caller is null ? ("upcoming", "Sign in to register. " + telecast) : ("registered", "You are registered. " + telecast);
    }

    private static string? Stamp(DateTimeOffset? date) => date is null ? null : QuizAdmin.Stamp(date.Value);

    /// <summary>
    /// PHP buildParticipationData: null without a form; else the form and the sheet's link template with the form and the member's own details filled in, as PHP's website did (index_quiz.php; {CITY} is "city, country").
    /// The app opens the address as it is and fills only {form_id}, so a placeholder the member has no value for is blanked, never sent.
    /// </summary>
    private static JsonObject? Participation(string? formId, QuizSettings settings, InfoCaller caller)
    {
        if (!Filled(formId))
        {
            return null;
        }

        var template = settings.Str("link_template");
        var address = !Filled(template)
            ? null
            : template!
                .Replace("{QUIZ_ID}", formId, StringComparison.Ordinal)
                .Replace("{TOKEN}", caller.Token.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{NAME}", Escaped(caller.Name), StringComparison.Ordinal)
                .Replace("{EMAIL}", Escaped(caller.Email), StringComparison.Ordinal)
                .Replace("{CITY}", Escaped(string.Join(", ", new[] { caller.City, caller.Country }.Where(part => !string.IsNullOrWhiteSpace(part)))), StringComparison.Ordinal)
                .Replace("{MOBILE}", Escaped(caller.Mobile), StringComparison.Ordinal);
        return new JsonObject { ["form_id"] = formId, ["form_base_url"] = address };
    }

    private static string Escaped(string? value) => Uri.EscapeDataString(value ?? string.Empty);

    private static JsonObject Assemble(QuizSettings settings, string type, string status, string? message, InfoCaller? caller, JsonObject timing, string middleKey, JsonObject middle)
    {
        var isSuperuser = caller?.IsSuperuser ?? false;
        return new JsonObject
        {
            ["type"] = type,
            ["name"] = settings.Str("quiz_title") ?? "Unknown Quiz",
            ["series"] = settings.Str("quiz_series"),
            ["description"] = settings.Str("quiz_date"),
            ["status"] = status,
            ["message"] = message,
            ["is_superuser"] = isSuperuser,
            ["timing"] = timing,
            [middleKey] = middle,
            ["banner"] = Filled(settings.Str("banner_url")) ? settings.Str("banner_url") : null,
            ["colors"] = new JsonObject
            {
                ["primary"] = settings.Str("color_heading") ?? "#ae3242",
                ["secondary"] = settings.Str("color_sub_heading") ?? "#510d25",
                ["background"] = settings.Str("color_background") ?? "#ffffff",
                ["text"] = settings.Str("color_text") ?? "#000000",
            },
            ["mode"] = settings.Str("mode"),
            ["youtube_url"] = "https://www.youtube.com/thestrongrope",
            ["admin_url"] = isSuperuser ? "/score/quiz_admin.php" : null,
            ["auth"] = new JsonObject
            {
                ["method"] = caller is null ? "none" : "firebase",
                ["can_register"] = caller is not null,
                ["user_token"] = caller?.Token,
            },
        };
    }
}
