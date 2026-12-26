using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminQuizReset;

// Slice: POST /admin/quiz/reset -> delete the cycle's data: the scoreboard, quiz day, timestamps, winners and participants documents. Contract: spec/api.yaml.
// PHP: routes/quiz_admin.php route_admin_quiz_reset (:332), QuizAdminModel deleteAll / archiveWinners / recordReplacedMany (models/quizadmin.php:~360-400). Order: quiz:admin (403), then quiz:reset
// (403 "Deleting all quiz data needs the quiz reset permission."), the lock (409 "Another quiz admin action is running. Try again in a moment."). Every winner about to be deleted (daily and Grand episodes, Mega, TSR Mega) is first appended to
// the replaced-winners record as kind "delete_all" (a Mega entry as a one-element list); that record and the settings survive. All in one transaction, so a failed archive deletes nothing. Event: assessment.quiz_state_changed {action: reset}.

internal static class AdminQuizResetSlice
{
    public static IEndpointRouteBuilder MapAdminQuizReset(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/admin/quiz/reset", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "Deleting all quiz data needs the quiz reset permission.");
        }

        await using var tx = await source.BeginAsync(ct);
        if (!await AssessmentLocks.TryTakeAsync(tx, AssessmentLocks.QuizAdmin, ct))
        {
            return QuizAdmin.Busy();
        }

        await QuizCycle.ArchiveWinnersAsync(tx, "delete_all", await QuizAdmin.ActorLabelAsync(tx, caller!, ct), clock, ct);
        await QuizStateStore.DeleteAsync(tx, QuizStateStore.CycleDocuments, ct);
        await QuizAdmin.EventAsync(tx, "reset", clock, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new JsonObject { ["outcome"] = "complete", ["message"] = "All quiz data was deleted.", ["changed"] = true }, AssessmentJson.Answers.JsonObject);
    }
}
