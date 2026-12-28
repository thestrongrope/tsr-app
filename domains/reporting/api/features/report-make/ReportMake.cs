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
// PUT /saved-reports/{key}/sharing {shared} -> 204. DELETE /saved-reports/{key} -> 204. GET /saved-reports/{key}/definition -> {title, definition}: what a change or a copy starts from.
// Order: sign-in (401), reports:read (403), then for figures, POST and PUT saved-reports:create (403), the report (404, or 422 for a ready-made one), whose it is (403), the body (422).

internal static class ReportMakeSlice
{
    private const int MostReports = 100;
    private const int ShortestTitle = 3;
    private const int LongestTitle = 80;

    internal sealed record SavedAnswer(string Key);

    internal sealed record DefinitionAnswer(string Title, JsonElement Definition);

    internal sealed record FigureAnswer(string Key, string Label, string Kind, string? Rule);

    internal sealed record FigureGroup(string Title, IReadOnlyList<FigureAnswer> Figures);

    internal sealed record FiguresAnswer(
        IReadOnlyList<FigureAnswer> Fields, IReadOnlyList<FigureGroup> Groups, IReadOnlyList<string> Groupings, IReadOnlyList<string> Places, IReadOnlyList<int> Days);

    private static readonly FiguresAnswer Offered = new(
        [.. FigureCatalog.Fields.Select(Of)], [.. FigureCatalog.Groups.Select(g => new FigureGroup(g.Title, [.. g.Figures.Select(Of)]))], MadeReport.Groupings, MadeReport.PlaceFields, MadeReport.Periods);

    private sealed record Opened(Caller Caller, ReportMakers Makers);

    public static IEndpointRouteBuilder MapReportMake(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/saved-reports/figures", FiguresAsync).RequireMember(createsMember: true);
        routes.MapPost("/saved-reports", CreateAsync).RequireMember(createsMember: true);
        routes.MapPut("/saved-reports/{key}", ChangeAsync).RequireMember(createsMember: true);
        routes.MapDelete("/saved-reports/{key}", DeleteAsync).RequireMember(createsMember: true);
        routes.MapPut("/saved-reports/{key}/sharing", ShareAsync).RequireMember(createsMember: true);
        routes.MapGet("/saved-reports/{key}/definition", DefinitionAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> FiguresAsync(HttpContext context, Permissions permissions, ClassReports reports, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return refusal!;
        }

        return opened.Makers.MayMake ? Results.Json(Offered, ReportingJson.Answers.FiguresAnswer) : Forbidden();
    }

    private static async Task<IResult> CreateAsync(HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return refusal!;
        }

        if (!opened.Makers.MayMake)
        {
            return Forbidden();
        }

        var (title, made, bad) = await BodyAsync(context, ct);
        if (made is null)
        {
            return bad!;
        }

        var (result, id) = await MadeReports.CreateAsync(db, opened.Caller.UserId, title, made.ToJson(), MostReports, ct);
        return result switch
        {
            MadeReportSaving.Saved => Results.Json(new SavedAnswer(ReportFinder.KeyOf(id)), ReportingJson.Answers.SavedAnswer, statusCode: StatusCodes.Status201Created),
            MadeReportSaving.TooMany => Invalid("You have 100 reports already. Delete one first."),
            _ => Forbidden(),
        };
    }

    private static async Task<IResult> ChangeAsync(string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return refusal!;
        }

        if (!opened.Makers.MayMake)
        {
            return Forbidden();
        }

        var (saved, unknown) = await SavedAsync(db, opened, key, ct);
        if (saved is null)
        {
            return unknown!;
        }

        if (!opened.Makers.MayChange(saved, opened.Caller))
        {
            return Forbidden();
        }

        var (title, made, bad) = await BodyAsync(context, ct);
        if (made is null)
        {
            return bad!;
        }

        return await MadeReports.ChangeAsync(db, saved.Id, opened.Caller.UserId, title, made.ToJson(), ct)
            ? Results.Json(new SavedAnswer(key), ReportingJson.Answers.SavedAnswer)
            : ReportOpening.UnknownReport();
    }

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

        // Anyone who may remove a report may stop sharing it; only its maker shares it.
        var share = asked.GetBoolean();
        if (share && !opened.Makers.MayChange(saved, opened.Caller))
        {
            return Forbidden();
        }

        return await MadeReports.ShareAsync(db, saved.Id, opened.Caller.UserId, opened.Makers.IsSuperAdmin, share, ct) ? Results.NoContent() : ReportOpening.UnknownReport();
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

        if (!opened.Makers.MayMake)
        {
            return Forbidden();
        }

        if (ReportCopies.Of(key) is { } copy)
        {
            return Definition(ReportCatalog.Find(key)!.Title, copy.ToJson());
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

    // The report, for someone who may delete it or stop sharing it. A reader who may not make reports and did not make this one is refused before it is looked for.
    private static async Task<(Opened? Opened, MadeReportSaved? Saved, IResult? Refusal)> RemovableAsync(
        string key, HttpContext context, Permissions permissions, ClassReports reports, NpgsqlDataSource db, CancellationToken ct)
    {
        var (opened, refusal) = await OpenAsync(context, permissions, reports, ct);
        if (opened is null)
        {
            return (null, null, refusal);
        }

        var (saved, unknown) = await SavedAsync(db, opened, key, ct);
        if (saved is not null && opened.Makers.MayRemove(saved, opened.Caller))
        {
            return (opened, saved, null);
        }

        return (null, null, saved is null && opened.Makers.MayMake ? unknown : Forbidden());
    }

    private static async Task<(MadeReportSaved? Saved, IResult? Refusal)> SavedAsync(NpgsqlDataSource db, Opened opened, string key, CancellationToken ct)
    {
        if (ReportCatalog.Find(key) is not null)
        {
            return (null, Invalid("A ready-made report cannot be changed"));
        }

        return await ReportFinder.SavedAsync(db, opened.Caller, key, ct) is { } saved ? (saved, null) : (null, ReportOpening.UnknownReport());
    }

    private static async Task<(string Title, MadeReport? Made, IResult? Refusal)> BodyAsync(HttpContext context, CancellationToken ct)
    {
        var (body, badBody) = await RequestBodies.ReadAsync(context.Request, ct);
        if (body is null)
        {
            return (string.Empty, null, badBody);
        }

        var asked = body.Get("title");
        var title = asked.ValueKind == JsonValueKind.String ? asked.GetString()!.Trim() : string.Empty;
        if (title.Length is < ShortestTitle or > LongestTitle || title.Any(char.IsControl))
        {
            return (title, null, Invalid("The title needs 3 to 80 characters"));
        }

        // A search is often a person's name.
        if (body.Has("search"))
        {
            return (title, null, Invalid("A search is not saved with a report"));
        }

        var made = MadeReport.Parse(body);
        return made.IsSuccess ? (title, made.Value, null) : (title, null, Invalid(made.Error!));
    }

    private static FigureAnswer Of(ReportColumn column) => new(column.Key, column.Label, ColumnAnswer.KindName(column.Kind), column.Rule);

    private static IResult Forbidden() => ReportOpening.Refused(noAccess: true, invalid: null);

    private static IResult Invalid(string detail) => Problem.Detail(StatusCodes.Status422UnprocessableEntity, detail);
}
