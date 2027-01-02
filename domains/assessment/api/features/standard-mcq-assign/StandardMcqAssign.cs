using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Notifications.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqAssign;

// Slice: POST /standard-mcqs/assign {language, ids, token} -> {assigned}: gives the MCQs of one language to a reviewer to check; token null takes them back (MCQT-R17, R21). Contract: spec/api.yaml.
// Order: standard-mcqs:update (401; 403, or 404 for a reviewer), body (413, 422), a language other than English, 1 to 500 MCQs and a holder of the review permission (422). An id without a lesson is passed over.
// assigned counts what changed: giving the same person the same MCQ again is nothing and alerts nobody; another person takes it from the one before, who is not alerted.
// A call that gives at least one sends one alert, in the same transaction.

internal static class StandardMcqAssignSlice
{
    private const int MaxIds = 500;

    internal sealed record Input(string? Language, IReadOnlyList<int>? Ids, int? Token);

    internal sealed record Body(int Assigned);

    public static IEndpointRouteBuilder MapStandardMcqAssign(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/standard-mcqs/assign", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(
        HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqAssignInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var language = McqLanguage.Of(input!.Language);
        int[] ids = [.. (input.Ids ?? []).Distinct()];
        if (Fault(language, ids) is { } fault)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, fault);
        }

        if (input.Token is { } asked && (await McqAccess.ReviewersAsync(source, permissions, ct)).All(r => r.Token != asked))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This member does not have the permission to review MCQs.");
        }

        await using var tx = await source.BeginAsync(ct);

        // The lock of putting in use and pasting: assigning locks the same lessons, in another order.
        if (!await AssessmentLocks.TryTakeAsync(tx, AssessmentLocks.StandardMcqUpdate, ct))
        {
            return McqStore.Busy();
        }

        var changed = input.Token is { } token
            ? await AssignAsync(tx, ids, language!, token, caller!.Token, clock.GetUtcNow(), ct)
            : await tx.ExecuteAsync($"delete from assessment.mcq_assignments where set_id = any({ids}) and language = {language!.Id}::citext", ct);
        if (changed > 0 && input.Token is { } reviewer)
        {
            await AlertAsync(tx, reviewer, changed, language!, ct);
        }

        await tx.CommitAsync(ct);
        return Results.Json(new Body(changed), AssessmentJson.Answers.StandardMcqAssigned);
    }

    private static string? Fault(McqLanguage? language, int[] ids)
    {
        if (language is null || language.Id == McqLanguage.English)
        {
            return "Choose a language to be reviewed";
        }

        if (ids.Length == 0)
        {
            return "Choose at least one MCQ";
        }

        return ids.Length > MaxIds ? $"Assign at most {MaxIds} MCQs at once." : null;
    }

    private static Task<int> AssignAsync(DbTx tx, int[] ids, McqLanguage language, int token, int by, DateTimeOffset at, CancellationToken ct) => tx.ExecuteAsync(
        $"""
        insert into assessment.mcq_assignments (set_id, language, token, assigned_by, assigned_at)
        select id, {language.Id}, {token}, {by}, {at} from assessment.mcq_sets where id = any({ids})
        on conflict (set_id, language) do update set token = excluded.token, assigned_by = excluded.assigned_by, assigned_at = excluded.assigned_at
        where mcq_assignments.token <> excluded.token
        """,
        ct);

    // A new notification each time: found again by its words, a second alert would reach no inbox.
    private static Task<int> AlertAsync(DbTx tx, int reviewer, int count, McqLanguage language, CancellationToken ct)
    {
        var text = count == 1
            ? $"1 standard MCQ in {language.Name} is assigned to you."
            : string.Create(CultureInfo.InvariantCulture, $"{count} standard MCQs in {language.Name} are assigned to you.");
        return NotificationsCommands.AnnounceAsync(
            tx,
            new Announcement(
                "Standard MCQs", text, "/standard-mcqs/reviews", "admin_announcement", $"mcq-assign:{Guid.NewGuid():N}", [reviewer], ReuseExisting: false),
            ct);
    }
}
