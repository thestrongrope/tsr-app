using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.ReportMake;

// Slices: the reports people make. Contract: spec/api.yaml.
// GET /saved-reports/figures -> what the form offers. POST /saved-reports {title, and the body of a preview} -> 201 {key}, private. PUT /saved-reports/{key} {the same} -> {key}, a new version.
// PUT /saved-reports/{key}/sharing {shared} -> 204. PUT /saved-reports/{key}/short-name {shortName} -> 204. DELETE /saved-reports/{key} -> 204. GET /saved-reports/{key}/definition -> {title, definition}: what a change or a copy starts from.
// POST and PUT take an optional shortName; a PUT without one keeps it.
// Order: sign-in (401), reports:read (403), the report (404, or 422 for a ready-made one), whose it is (403), the body (422). Sharing also needs saved-reports:create.

internal static class ReportMakeSlice
{
    internal sealed record SavedAnswer(string Key);

    internal sealed record DefinitionAnswer(string Title, JsonElement Definition);

    private sealed record Opened(Caller Caller, ReportMakers Makers);

    private sealed record Body(string Title, MadeReport Made, bool Renamed, string? ShortName);

    public static IEndpointRouteBuilder MapReportMake(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/figures", FiguresAsync).RequireMember(createsMember: true);
        routes.MapPost("/saved-reports", CreateAsync).RequireMember(createsMember: true);
        routes.MapPut("/saved-reports/{key}", ChangeAsync).RequireMember(createsMember: true);
        routes.MapDelete("/saved-reports/{key}", DeleteAsync).RequireMember(createsMember: true);
        routes.MapPut("/saved-reports/{key}/sharing", ShareAsync).RequireMember(createsMember: true);
        routes.MapPut("/saved-reports/{key}/short-name", RenameAsync).RequireMember(createsMember: true);
        routes.MapGet("/saved-reports/{key}/definition", DefinitionAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> FiguresAsync(HttpContext context, Permissions permissions, ClassReports reports, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        return opened is null ? refusal! : Results.Json(OfferedFigures.All, ReportingJson.Answers.FiguresAnswer);
    }

    private static async Task<IResult> CreateAsync(HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return refusal!;
        }

        var (body, bad) = await BodyAsync(context, ct);
        if (body is null)
        {
            return bad!;
        }

        var (key, notSaved) = await SavedQuestions.SaveAsync(db, opened.Caller.UserId, body.Title, body.Made, body.ShortName, app: null, ct);
        return key is null
            ? SavedQuestions.Refusal(notSaved!)
            : Results.Json(new SavedAnswer(key), ReportingJson.Answers.SavedAnswer, statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> ChangeAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, saved, refusal) = await OwnAsync(key, context, permissions, reports, db, ct);
        if (opened is null || saved is null)
        {
            return refusal!;
        }

        var (body, bad) = await BodyAsync(context, ct);
        if (body is null)
        {
            return bad!;
        }

        var result = await MadeReports.ChangeAsync(db, saved.Id, opened.Caller.UserId, opened.Makers.MayShare, body.Title, body.Made.ToJson(), ct, body.Renamed, body.ShortName);
        return result == MadeReportSaving.Saved
            ? Results.Json(new SavedAnswer(key), ReportingJson.Answers.SavedAnswer)
            : NotDone(result, body.ShortName);
    }

    private static async Task<IResult> RenameAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, saved, refusal) = await OwnAsync(key, context, permissions, reports, db, ct);
        if (opened is null || saved is null)
        {
            return refusal!;
        }

        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (body is null)
        {
            return badBody!;
        }

        var (name, bad) = body.Has("shortName") ? SavedQuestions.ShortNameOf(body.Get("shortName")) : (null, SavedQuestions.BadShortName);
        if (bad is not null)
        {
            return Invalid(bad);
        }

        var result = await MadeReports.RenameAsync(db, saved.Id, opened.Caller.UserId, opened.Makers.MayShare, name, ct);
        return result == MadeReportSaving.Saved ? Results.NoContent() : NotDone(result, name);
    }

    // A change that found no report of the caller's, or a short name that is taken.
    private static IResult NotDone(MadeReportSaving result, string? shortName) =>
        result == MadeReportSaving.NotSaved ? ReportOpening.UnknownReport() : SavedQuestions.Refusal(SavedQuestions.WhyNot(result, shortName));

    private static async Task<IResult> ShareAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, saved, refusal) = await RemovableAsync(key, context, permissions, reports, db, ct);
        if (opened is null || saved is null)
        {
            return refusal!;
        }

        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (body is null)
        {
            return badBody!;
        }

        var asked = body.Get("shared");
        if (asked.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return Invalid("Shared must be true or false");
        }

        // Anyone who may remove a report may stop sharing it; only its maker, with the permission, shares it.
        var share = asked.GetBoolean();
        if (share && !(opened.Makers.MayShare && opened.Makers.MayChange(saved, opened.Caller)))
        {
            return Forbidden();
        }

        var result = await MadeReports.ShareAsync(db, saved.Id, opened.Caller.UserId, opened.Makers.IsSuperAdmin, share, ct);
        return result == MadeReportSaving.Saved ? Results.NoContent() : NotDone(result, saved.ShortName);
    }

    private static async Task<IResult> DeleteAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, saved, refusal) = await RemovableAsync(key, context, permissions, reports, db, ct);
        if (opened is null || saved is null)
        {
            return refusal!;
        }

        return await MadeReports.DeleteAsync(db, saved.Id, opened.Caller.UserId, opened.Makers.IsSuperAdmin, ct) ? Results.NoContent() : ReportOpening.UnknownReport();
    }

    // As it was saved, also when it names a figure there no longer is, so that its maker can take that out.
    private static async Task<IResult> DefinitionAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return refusal!;
        }

        if (ReportCopies.Of(key) is { } copy)
        {
            return Definition(ReportCatalog.Find(key)!.Title, copy.ToJson());
        }

        if (await ReportFinder.QuestionAsync(db, opened.Caller, key, ct) is { } question)
        {
            if (StudentQuestion.Parse(question.Definition) is not null)
            {
                return Problem.Detail(StatusCodes.Status422UnprocessableEntity, StudentQuestion.AskAgain);
            }

            var asked = ReportFinder.Parse(question.Definition);
            return Definition(asked.IsSuccess ? SavedQuestions.TitleOf(asked.Value!) : "Question", question.Definition);
        }

        return await ReportFinder.SavedAsync(db, opened.Caller, key, ct) is { } saved ? Definition(saved.Title, saved.Definition) : ReportOpening.UnknownReport();
    }

    private static IResult Definition(string title, string json)
    {
        using var parsed = JsonDocument.Parse(json);
        return Results.Json(new DefinitionAnswer(title, parsed.RootElement.Clone()), ReportingJson.Answers.DefinitionAnswer);
    }

    private static async Task<(Opened? Opened, IResult? Refusal)> OpenAsync(HttpContext context, Permissions permissions, ClassReports reports, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, Problem.Unauthenticated());
        }

        return await reports.MayReadAsync(caller, ct) ? (new Opened(caller, await ReportMakers.OfAsync(permissions, caller, ct)), null) : (null, Forbidden());
    }

    // The report, for its maker.
    private static async Task<(Opened? Opened, MadeReportSaved? Saved, IResult? Refusal)> OwnAsync(
        string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return (null, null, refusal);
        }

        var (saved, unknown) = await SavedAsync(db, opened, key, ct);
        if (saved is null)
        {
            return (null, null, unknown);
        }

        return opened.Makers.MayChange(saved, opened.Caller) ? (opened, saved, null) : (null, null, Forbidden());
    }

    // The report, for someone who may delete it or stop sharing it.
    private static async Task<(Opened? Opened, MadeReportSaved? Saved, IResult? Refusal)> RemovableAsync(
        string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return (null, null, refusal);
        }

        var (saved, unknown) = await SavedAsync(db, opened, key, ct);
        if (saved is null)
        {
            return (null, null, unknown);
        }

        return opened.Makers.MayRemove(saved, opened.Caller) ? (opened, saved, null) : (null, null, Forbidden());
    }

    private static async Task<(MadeReportSaved? Saved, IResult? Refusal)> SavedAsync(NpgsqlDataSource db, Opened opened, string key, CancellationToken ct)
    {
        if (ReportCatalog.Find(key) is not null)
        {
            return (null, Invalid("A ready-made report cannot be changed"));
        }

        return await ReportFinder.SavedAsync(db, opened.Caller, key, ct) is { } saved ? (saved, null) : (null, ReportOpening.UnknownReport());
    }

    private static async Task<(Body? Body, IResult? Refusal)> BodyAsync(HttpContext context, CancellationToken ct)
    {
        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (body is null)
        {
            return (null, badBody);
        }

        var asked = body.Get("title");
        var title = asked.ValueKind == JsonValueKind.String ? asked.GetString()!.Trim() : string.Empty;
        if (SavedQuestions.TitleRefusal(title) is { } badTitle)
        {
            return (null, Invalid(badTitle));
        }

        var (name, badName) = body.Has("shortName") ? SavedQuestions.ShortNameOf(body.Get("shortName")) : (null, null);
        if (badName is not null)
        {
            return (null, Invalid(badName));
        }

        // A search is often a person's name.
        if (body.Has("search"))
        {
            return (null, Invalid(SavedQuestions.NoSearch));
        }

        var made = MadeReport.Parse(body);
        return made.IsSuccess ? (new Body(title, made.Value!, body.Has("shortName"), name), null) : (null, Invalid(made.Error!));
    }

    private static IResult Forbidden() => ReportOpening.Refused(noAccess: true, invalid: null);

    private static IResult Invalid(string detail) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, detail);
}
