using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A report run for one reader, before the level and search filters.</summary>
internal sealed record OpenedReport(McqSyllabusData Data, ReportTable Table);

/// <summary>A report with the level and search filters in force (null: none) and the lines they leave.</summary>
internal sealed record FilteredReport(McqSyllabusData Data, ReportTable Table, string? Level, string? Search, IReadOnlyList<ReportLine> Lines);

/// <summary>What the three routes share: reading the dataset within the time limit, the filters, the refusals and the run log.</summary>
internal static partial class ReportOpening
{
    public const string ScopeNote = "Only the classes you may see";

    public static IResult TooLarge() =>
        Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This report is too large to show. Choose a level or search for a class.");

    private static IResult Incomplete() => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This report is too large to show.");

    public static IResult UnknownReport() => Problem.Detail(StatusCodes.Status404NotFound, "Report not found");

    /// <summary>The last value of a query parameter, or null when it is not given.</summary>
    public static string? Query(HttpContext context, string name)
    {
        var values = context.Request.Query[name];
        return values.Count == 0 ? null : values[^1];
    }

    /// <summary>403 without access; 422 when the dataset is not whole; 503 when reading and calculating, or one query, ran out of time.</summary>
    public static async Task<(OpenedReport? Report, IResult? Refusal)> OpenAsync(
        HttpContext context, McqSyllabusDataset dataset, Caller caller, ReportDefinition definition, ReportLimits limits, CancellationToken ct)
    {
        // As the MCQ adherence report reads it: only the exact text "2" is ladies.
        var asked = Query(context, "gender");
        int? gender = asked is null ? null : asked == "2" ? 2 : 1;
        using var timer = new CancellationTokenSource(limits.Time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            var data = await dataset.ReadAsync(caller, gender, linked.Token);
            if (data is null)
            {
                return (null, Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to do that"));
            }

            if (!data.Complete)
            {
                return (null, Incomplete());
            }

            var table = ReportRunner.Run(definition, data.Rows);
            linked.Token.ThrowIfCancellationRequested();
            return (new OpenedReport(data, table), null);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return (null, OutOfTime(context, definition));
        }
        // A database command that ran into its own timeout.
        catch (NpgsqlException e) when (e.InnerException is TimeoutException)
        {
            return (null, OutOfTime(context, definition));
        }
    }

    /// <summary><see cref="OpenAsync"/>, then the level (422 when it is not one of the reader's) and the search.</summary>
    public static async Task<(FilteredReport? Report, IResult? Refusal)> OpenFilteredAsync(
        HttpContext context, McqSyllabusDataset dataset, Caller caller, ReportDefinition definition, ReportLimits limits, CancellationToken ct)
    {
        var (report, refusal) = await OpenAsync(context, dataset, caller, definition, limits, ct);
        if (report is null)
        {
            return (null, refusal);
        }

        var asked = Text(context, "level");
        var level = report.Table.Levels.FirstOrDefault(l => string.Equals(l, asked, StringComparison.OrdinalIgnoreCase));
        if (asked is not null && level is null)
        {
            return (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown level"));
        }

        var search = Text(context, "search");
        return (new FilteredReport(report.Data, report.Table, level, search, ReportRunner.Filter(report.Table, level, search)), null);
    }

    /// <summary>Records a run that answered. The search text is never passed on, only that there was one.</summary>
    public static Task RecordAsync(
        HttpContext context, Caller caller, ReportDefinition definition, string kind, int gender, string? level, bool searched, int rows, CancellationToken ct) =>
        PlatformCommands.RecordReportRunAsync(context, new ReportRun(caller.UserId, definition.Key, definition.Version, kind, gender, level, searched, rows), ct);

    // No filter helps: the level and the search apply after the read.
    private static IResult OutOfTime(HttpContext context, ReportDefinition definition)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Tsr.Reporting.Api.Domain.ReportOpening");
        LogOutOfTime(logger, definition.Key);
        return Problem.Detail(StatusCodes.Status503ServiceUnavailable, "The report could not be prepared in time. Please try again.");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved report {Report} could not be prepared in time")]
    private static partial void LogOutOfTime(ILogger logger, string report);

    private static string? Text(HttpContext context, string name)
    {
        var text = Query(context, name)?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
