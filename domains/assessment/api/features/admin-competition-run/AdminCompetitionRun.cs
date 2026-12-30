using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionRun;

// Slice: what a quiz admin does while a quiz runs. GET /admin/competitions/{id}/run -> the report (domain/CompetitionRun.cs); PUT .../left-out/{token} {left_out} -> leave a member out of the draw or take them off the list (the choice by hand wins);
// POST .../test-entries/clear -> delete the entries and winners of a quiz in testing; POST .../entries {open, version} -> close all entries, or open them again (live or in testing; the dates stay); POST .../publish {latest_winner} -> put every drawn, unpublished winner on the public page (409 when there is none, or when winners were drawn since the report the admin checked). Each answers the report. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), for clearing also quiz:reset (403), body (413, 422), the quiz (404), then 404 for a number no member has, 409 for clearing a quiz that is live. A number since linked to a member is read as the member's.
// A close takes the quiz row's exclusive lock, which an entry shares: no entry is stored after the admin has seen the quiz closed. It is made at the version read (409).
// Events assessment.competition_changed {competitionId, action: left_out_changed|test_entries_cleared|entries_closed|entries_opened|winners_published}, never a number or a name.

internal static class AdminCompetitionRunSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionRun(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/competitions/{id}/run", ReadAsync).RequireMember(createsMember: true);
        routes.MapPut("/admin/competitions/{id}/left-out/{token}", LeaveOutAsync).RequireMember(createsMember: true);
        routes.MapPost("/admin/competitions/{id}/test-entries/clear", ClearAsync).RequireMember(createsMember: true);
        routes.MapPost("/admin/competitions/{id}/entries", SetEntriesAsync).RequireMember(createsMember: true);
        routes.MapPost("/admin/competitions/{id}/publish", PublishAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ReadAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        var quiz = int.TryParse(id, CultureInfo.InvariantCulture, out var number) ? await CompetitionStore.FindAsync(tx, number, ct) : null;
        return quiz is null
            ? Refusals.QuizNotFound()
            : Results.Json(await CompetitionRun.ReportAsync(tx, quiz, canReset, clock, false, ct), AssessmentJson.Competitions.RunBody);
    }

    private static async Task<IResult> LeaveOutAsync(
        string id, string token, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.LeftOutInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (input!.LeftOut is not { } leftOut)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "left_out: true or false");
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var member = int.TryParse(token, CultureInfo.InvariantCulture, out var sent) ? (await LinkedTokens.ResolveAsync(tx, [sent], ct))[sent] : 0;
        if (!(await CompetitionEntryStore.ProfilesAsync(tx, [member], ct)).ContainsKey(member))
        {
            return Problem.Detail(StatusCodes.Status404NotFound, "No member has this number.");
        }

        await CompetitionEntryStore.SetHandChoiceAsync(tx, number, new HandChoice(member, leftOut), caller!.Token, clock.GetUtcNow(), ct);
        await CompetitionStore.EventAsync(tx, number, "left_out_changed", clock, ct);
        var report = await CompetitionRun.ReportAsync(tx, (await CompetitionStore.FindAsync(tx, number, ct))!, canReset, clock, false, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }

    private static async Task<IResult> SetEntriesAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.EntriesInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (input!.Open is not { } open || input.Version is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "open: true or false, with the version of the quiz");
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is not { } version)
        {
            return Refusals.QuizNotFound();
        }

        if (version != input.Version)
        {
            return CompetitionStore.Changed();
        }

        await CompetitionStore.SetEntriesClosedAsync(tx, number, !open, caller!.Token, clock, ct);
        await CompetitionStore.EventAsync(tx, number, open ? "entries_opened" : "entries_closed", clock, ct);
        var report = await CompetitionRun.ReportAsync(tx, (await CompetitionStore.FindAsync(tx, number, ct))!, canReset, clock, false, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }

    private static async Task<IResult> PublishAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.PublishInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        if (input!.LatestWinner is not { } seen)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "latest_winner: the number in the report");
        }

        var canReset = await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct);
        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var latest = (await CompetitionEntryStore.WinnersAsync(tx, number, ct)).Select(w => w.Id).DefaultIfEmpty().Max();
        if (latest != seen)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "The winners were drawn again. Refresh, check them, and publish then.");
        }

        if (await CompetitionEntryStore.PublishWinnersAsync(tx, number, clock.GetUtcNow(), ct) == 0)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "There are no new winners to publish.");
        }

        await CompetitionStore.EventAsync(tx, number, "winners_published", clock, ct);
        var report = await CompetitionRun.ReportAsync(tx, (await CompetitionStore.FindAsync(tx, number, ct))!, canReset, clock, false, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }

    private static async Task<IResult> ClearAsync(
        string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!await permissions.CanAsync(caller!, "quiz:reset", AccessTarget.None, ct))
        {
            return Problem.Detail(StatusCodes.Status403Forbidden, "Clearing test entries needs the quiz reset permission.");
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionStore.LockAsync(tx, number, ct) is null)
        {
            return Refusals.QuizNotFound();
        }

        var quiz = (await CompetitionStore.FindAsync(tx, number, ct))!;
        if (quiz.State != Competition.Testing)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "Only a quiz in testing can be cleared.");
        }

        await CompetitionEntryStore.ClearAsync(tx, number, ct);
        await CompetitionStore.EventAsync(tx, number, "test_entries_cleared", clock, ct);
        var report = await CompetitionRun.ReportAsync(tx, quiz, true, clock, false, ct);
        await tx.CommitAsync(ct);
        return Results.Json(report, AssessmentJson.Competitions.RunBody);
    }
}
