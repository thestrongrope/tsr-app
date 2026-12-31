using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A report as the screen gets it: the same answer for a ready-made report and for one being made.</summary>
internal static class ReportRunning
{
    internal sealed record GenderFilter(int Value, IReadOnlyList<int> Choices);

    internal sealed record LevelFilter(string? Value, IReadOnlyList<string> Choices);

    internal sealed record PlaceFilter(string? Value, IReadOnlyList<string> Choices);

    internal sealed record PeriodFilter(string From, string To, bool CanChange);

    // A report without a period leaves it out; the other filters are written when null.
    internal sealed record Filters(
        GenderFilter Gender, LevelFilter Level, string? Search, PlaceFilter Country, PlaceFilter City,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PeriodFilter? Period);

    // Never a number or a teacher's token.
    internal sealed record RowMessage(bool CanOpen, string? OpenedBy, string? OpenedAt);

    // A report without messages leaves it out.
    internal sealed record RunRow(
        int Id, IReadOnlyList<object?> Cells,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RowMessage? Message);

    /// <summary>Who made the report and what this reader may do with it. A ready-made report leaves it out.</summary>
    internal sealed record MadeBy(string? By, bool Mine, bool Shared, bool CanChange, bool CanRemove);

    internal sealed record Answer(
        string Key, int Version, string Title, string Description, string ScopeNote, Filters Filters, IReadOnlyList<ColumnAnswer> Columns, IReadOnlyList<RunRow> Rows,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MadeBy? Made, bool CanCopy);

    /// <summary>The lines of a run with these filters; 422 also when there are more than a screen takes.</summary>
    private static async Task<(FilteredReport? Report, IResult? Refusal)> OpenAsync(
        HttpContext context, ClassReports reports, Caller caller, ReportDefinition definition, ReportFilters filters, ReportLimits limits, CancellationToken ct)
    {
        var (report, refusal) = await ReportOpening.OpenFilteredAsync(context, reports, caller, definition, filters, limits, ct);
        if (report is null)
        {
            return (null, refusal);
        }

        return limits.AllowsScreen(definition, report.Lines.Count) ? (report, null) : (null, ReportOpening.TooLarge());
    }

    /// <summary>Runs the definition with the filters of the request, and records the run, in the reader's history too unless it is a preview. <paramref name="made"/> and <paramref name="canCopy"/> go into the answer as they are.</summary>
    public static async Task<IResult> AnswerAsync(
        HttpContext context, Caller caller, ReportDefinition definition, ClassReports reports, ReportLimits limits, NpgsqlDataSource db, CancellationToken ct,
        MadeBy? made = null, bool canCopy = false)
    {
        var sent = ReportFilters.Of(context);
        var (report, refusal) = await OpenAsync(context, reports, caller, definition, sent, limits, ct);
        if (report is null)
        {
            return refusal!;
        }

        var by = report.By;
        var (rows, outOfTime) = await ReportOpening.InTimeAsync<IReadOnlyList<RunRow>>(
            context, definition, limits, async within => (await RowsAsync(db, definition, report.Lines, within), null), ct);
        if (rows is null)
        {
            return outOfTime!;
        }

        var filters = new Filters(
            new GenderFilter(report.Data.Gender, report.Data.GenderChoices), new LevelFilter(by.Level, report.Table.Levels), by.Search,
            new PlaceFilter(by.Country, report.Table.Countries), new PlaceFilter(by.City, report.Table.Cities), PeriodOf(definition, report.Data));
        var answer = new Answer(
            definition.Key, definition.Version, definition.Title, definition.Description, definition.ScopeNote, filters,
            [.. report.Definition.Columns.Select(ColumnAnswer.Of)], rows, made, canCopy);
        await ReportOpening.RecordAsync(context, caller, definition, "view", report.Data.Gender, by.Level, by.Search is not null, report.Lines.Count, ct);
        if (definition.Key != ReportFinder.PreviewKey)
        {
            await ReportOpening.KeepRunAsync(context, caller, definition.Key, report, sent, ct);
        }

        return Results.Json(answer, ReportingJson.Answers.RunAnswer);
    }

    private static async Task<IReadOnlyList<RunRow>> RowsAsync(NpgsqlDataSource db, ReportDefinition definition, IReadOnlyList<ReportLine> lines, CancellationToken ct)
    {
        if (!definition.HasMessage)
        {
            return [.. lines.Select(l => new RunRow(l.ClassId, l.Cells, null))];
        }

        var teachers = lines.Where(l => l.TeacherToken is not null).ToDictionary(l => l.ClassId, l => l.TeacherToken!.Value);
        var opened = await ReportMessages.LastOpenedAsync(db, definition.Key, teachers, ct);
        return [.. lines.Select(l =>
        {
            var last = opened.GetValueOrDefault(l.ClassId);
            return new RunRow(l.ClassId, l.Cells, new RowMessage(l.CanMessage, last?.By, last is null ? null : Stamp(last.At)));
        })];
    }

    public static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static PeriodFilter? PeriodOf(ReportDefinition definition, ClassReportData data) =>
        data is { From: { } from, To: { } to } ? new(ReportRunner.Day(from), ReportRunner.Day(to), definition.PeriodCanChange) : null;
}
