using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportQuestions;

// Slices: the reader's latest questions, asked through an AI app. Contract: spec/api.yaml.
// GET /report-questions?count -> {questions}, newest first. POST /report-questions/{key}/save {shortName, title, days} -> 201 {key}, a private report. DELETE /report-questions/{key} -> 204.
// Order: sign-in (401), reports:read (403), the question (404; only the reader's own), the body or the count (422). Running and opening one are the saved report routes, by the same key.

internal static class ReportQuestionsSlice
{
    internal sealed record SaveBody(string Title, string ShortName, MadeReport Made);

    public static IEndpointRouteBuilder MapReportQuestions(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/report-questions", ListAsync).RequireMember(createsMember: true);
        routes.MapPost("/report-questions/{key}/save", SaveAsync).RequireMember(createsMember: true);
        routes.MapDelete("/report-questions/{key}", DeleteAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ListAsync(HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await OpenAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        var asked = ReportOpening.Query(context, "count");
        var count = SavedQuestions.LatestShown;
        if (asked is not null && !(int.TryParse(asked, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count is >= 1 and <= SavedQuestions.MostShown))
        {
            return Invalid(SavedQuestions.BadCount);
        }

        var questions = await SavedQuestions.LatestAsync(db, reports, caller, count, numbered: false, ct);
        return Results.Json(new QuestionsAnswer(questions), ReportingJson.Answers.QuestionsAnswer);
    }

    private static async Task<IResult> SaveAsync(string key, HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await OpenAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        if (await ReportFinder.QuestionAsync(db, caller, key, ct) is not { } question)
        {
            return NotFound();
        }

        if (StudentQuestion.Parse(question.Definition) is not null)
        {
            return Invalid(StudentQuestion.AskAgain);
        }

        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (body is null)
        {
            return badBody!;
        }

        var (save, bad) = SaveOf(question, body);
        if (save is null)
        {
            return Invalid(bad!);
        }

        // Saved in TSR, so no app is named as the one it was saved through.
        var (saved, notSaved) = await SavedQuestions.SaveAsync(db, caller.UserId, save.Title, save.Made, save.ShortName, app: null, ct);
        return saved is null
            ? SavedQuestions.Refusal(notSaved!)
            : Results.Json(new ReportMake.ReportMakeSlice.SavedAnswer(saved), ReportingJson.Answers.SavedAnswer, statusCode: StatusCodes.Status201Created);
    }

    private static (SaveBody? Body, string? Refusal) SaveOf(ReportQuestion question, JsonBody body)
    {
        var days = body.Get("days");
        int? period = null;
        if (days.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            if (days.ValueKind != JsonValueKind.Number || !days.TryGetInt32(out var number) || !MadeReport.Periods.Contains(number))
            {
                return (null, SavedQuestions.BadDays);
            }

            period = number;
        }

        var (made, refused) = SavedQuestions.ToSave(question, period);
        if (made is null)
        {
            return (null, refused);
        }

        var (name, badName) = SavedQuestions.ShortNameOf(body.Get("shortName").ValueKind == JsonValueKind.String ? body.Get("shortName").GetString()! : string.Empty);
        if (name is null)
        {
            return (null, badName);
        }

        var asked = body.Get("title");
        var title = asked.ValueKind == JsonValueKind.String ? asked.GetString()!.Trim() : SavedQuestions.TitleOf(made);
        return SavedQuestions.TitleRefusal(title) is { } badTitle ? (null, badTitle) : (new SaveBody(title, name, made), null);
    }

    private static async Task<IResult> DeleteAsync(string key, HttpContext context, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (caller, refusal) = await OpenAsync(context, reports, ct);
        if (caller is null)
        {
            return refusal!;
        }

        var question = await ReportFinder.QuestionAsync(db, caller, key, ct);
        return question is not null && await MadeReports.DeleteQuestionAsync(db, question.Id, caller.UserId, ct) ? Results.NoContent() : NotFound();
    }

    private static async Task<(Caller? Caller, IResult? Refusal)> OpenAsync(HttpContext context, ClassReports reports, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, Problem.Unauthenticated());
        }

        return await reports.MayReadAsync(caller, ct) ? (caller, null) : (null, ReportOpening.Refused(noAccess: true, invalid: null));
    }

    private static IResult NotFound() => Problem.Detail(StatusCodes.Status404NotFound, SavedQuestions.Unknown);

    private static IResult Invalid(string detail) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, detail);
}
