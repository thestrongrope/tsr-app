using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.AdminCompetitionThemes;

// Slice: GET /admin/competition-themes -> every theme by name, as {items}; POST {name, rules_text} -> a new one; PUT /{id} {version, name, rules_text} -> change it; DELETE /{id} -> remove it and its
// pictures, and answer the themes left. No quiz changes: a quiz holds copies. Contract: spec/api.yaml.
// Order: quiz:admin (401, 403), body (413, 422), the checks of domain/CompetitionTheme.cs (422), the theme (404), the version (409), the name (409 in use); a create is also refused at 100 themes (422).

internal static class AdminCompetitionThemesSlice
{
    public static IEndpointRouteBuilder MapAdminCompetitionThemes(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/competition-themes", ListAsync).RequireMember(createsMember: true);
        routes.MapPost("/admin/competition-themes", CreateAsync).RequireMember(createsMember: true);
        routes.MapPut("/admin/competition-themes/{id}", SaveAsync).RequireMember(createsMember: true);
        routes.MapDelete("/admin/competition-themes/{id}", RemoveAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> ListAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        return Results.Json(new ThemeList(await CompetitionThemeStore.ListAsync(tx, ct)), AssessmentJson.Competitions.ThemeList);
    }

    private static async Task<IResult> CreateAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, inputRefusal) = await ReadInputAsync(context, ct);
        if (inputRefusal is not null)
        {
            return inputRefusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (await CompetitionThemeStore.CountAsync(tx, ct) >= CompetitionThemeStore.MaxThemes)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, $"There can be at most {CompetitionThemeStore.MaxThemes} themes. Remove one first.");
        }

        if (await CompetitionThemeStore.InsertAsync(tx, input!.Name!, input.RulesText!, caller!.Token, clock, ct) is not { } id)
        {
            return CompetitionThemeStore.NameInUse();
        }

        var created = await CompetitionThemeStore.FindAsync(tx, id, ct);
        await tx.CommitAsync(ct);
        return Results.Json(created!, AssessmentJson.Competitions.ThemeBody);
    }

    private static async Task<IResult> SaveAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, inputRefusal) = await ReadInputAsync(context, ct);
        if (inputRefusal is not null)
        {
            return inputRefusal;
        }

        if (input!.Version is null)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, "version is required");
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionThemeStore.LockAsync(tx, number, ct) is not { } version)
        {
            return CompetitionThemeStore.NotFound();
        }

        if (input.Version != version)
        {
            return Problem.Detail(StatusCodes.Status409Conflict, "Someone else saved this theme. Open it again and make your change there.");
        }

        try
        {
            await CompetitionThemeStore.UpdateAsync(tx, number, input.Name!, input.RulesText!, caller!.Token, clock, ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return CompetitionThemeStore.NameInUse();
        }

        var saved = await CompetitionThemeStore.FindAsync(tx, number, ct);
        await tx.CommitAsync(ct);
        return Results.Json(saved!, AssessmentJson.Competitions.ThemeBody);
    }

    private static async Task<IResult> RemoveAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        var (_, refusal) = await QuizAdmin.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        await using var tx = await source.BeginAsync(ct);
        if (!int.TryParse(id, CultureInfo.InvariantCulture, out var number) || await CompetitionThemeStore.DeleteAsync(tx, number, ct) == 0)
        {
            return CompetitionThemeStore.NotFound();
        }

        var left = await CompetitionThemeStore.ListAsync(tx, ct);
        await tx.CommitAsync(ct);
        return Results.Json(new ThemeList(left), AssessmentJson.Competitions.ThemeList);
    }

    // The sent theme with its texts trimmed, or the refusal.
    private static async Task<(ThemeInput? Input, IResult? Refusal)> ReadInputAsync(HttpContext context, CancellationToken ct)
    {
        var (input, refusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Competitions.ThemeInput, ct);
        if (refusal is not null)
        {
            return (null, refusal);
        }

        return ThemeCheck.Error(input!) is { } error
            ? (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, error))
            : (input! with { Name = input.Name!.Trim(), RulesText = input.RulesText?.Trim() ?? string.Empty }, null);
    }
}
