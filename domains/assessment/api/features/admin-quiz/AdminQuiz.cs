using System.Data.Common;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminQuiz;

// Slice: GET /admin/quiz -> the quiz competition overview for the admin screen. Contract: spec/api.yaml.
// PHP: routes/quiz_admin.php route_admin_quiz (:233), QuizAdminModel overview (models/quizadmin.php:~560) and its views. Order: quiz:admin (403). Reads only: no sheet, no lock.
// Reads: the state documents (settings, quiz_day, timestamps, winners, participants), and, once a download stored participants, the feasibility read of member data (membership.v_members) and enrolments
// (classes.v_enrolments, classes.v_classes) for the funnel counts and the draw gates. A failure of that read leaves eligibility empty and the gates asking for the scoreboard (PHP logs the class only).
// can_reset: whether the caller holds quiz:reset. The replaced-winners record and token lists are never sent; the settings, responses and scoreboard sheet ids are (the admin's links, null when not configured). Shape: domain/QuizOverview.cs.

internal static partial class AdminQuizSlice
{
    public static IEndpointRouteBuilder MapAdminQuiz(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/quiz", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, IOptions<GoogleSheetsSettings> sheets, ILoggerFactory loggers, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        var settings = new QuizSettings(await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Settings, ct));
        var timestamps = await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Timestamps, ct);
        var winners = await QuizStateStore.LoadObjectAsync(tx, QuizStateStore.Winners, ct);
        var quizDay = await QuizStateStore.LoadQuizDayAsync(tx, ct);
        var feasibility = await FeasibilityOrNullAsync(tx, settings, loggers.CreateLogger("Tsr.Assessment.Api.AdminQuiz"), ct);
        return Results.Json(QuizOverview.Build(settings, winners, timestamps, quizDay, feasibility, canReset, sheets.Value.QuizSettingsSheetId), AssessmentJson.Answers.JsonObject);
    }

    private static async Task<Feasibility?> FeasibilityOrNullAsync(DbTx tx, QuizSettings settings, ILogger log, CancellationToken ct)
    {
        if (!settings.Loaded || settings.TotalQuizzes > QuizSettings.MaxEpisodes || !await QuizStateStore.ExistsAsync(tx, QuizStateStore.Participants, ct))
        {
            return null;
        }

        try
        {
            return await QuizAdmin.FeasibilityAsync(tx, settings, ct);
        }
        catch (DbException e)
        {
            LogEligibilityFailed(log, e.GetType().Name);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Quiz eligibility could not be computed ({ErrorType})")]
    private static partial void LogEligibilityFailed(ILogger logger, string errorType);
}
