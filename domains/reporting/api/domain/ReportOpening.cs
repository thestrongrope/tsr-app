using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>A report run for one reader, before the level and search filters. <paramref name="Definition"/> has the columns of this run.</summary>
internal sealed record OpenedReport(ReportDefinition Definition, ClassReportData Data, ReportTable Table);

/// <summary>A report with the filters in force and the lines they leave.</summary>
internal sealed record FilteredReport(ReportDefinition Definition, ClassReportData Data, ReportTable Table, ReportNarrowing By, IReadOnlyList<ReportLine> Lines);

/// <summary>What the routes share: reading the class data within the time limit, the filters, the refusals and the run log.</summary>
internal static partial class ReportOpening
{
    public static IResult TooLarge() =>
        Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This report is too large to show. Choose a level or search for a class.");

    public static IResult Incomplete() => Problem.Detail(StatusCodes.Status422UnprocessableEntity, "This report is too large to show.");

    public static IResult UnknownReport() => Problem.Detail(StatusCodes.Status404NotFound, "Report not found");

    /// <summary>The last value of a query parameter, or null when it is not given.</summary>
    public static string? Query(HttpContext context, string name)
    {
        var values = context.Request.Query[name];
        return values.Count == 0 ? null : values[^1];
    }

    /// <summary>The gender asked for, as the MCQ adherence report reads it: only the exact text "2" is ladies; null when none is asked.</summary>
    public static int? GenderOf(string? asked) => asked is null ? null : asked == "2" ? 2 : 1;

    /// <summary>403 without access; 422 when the dates are refused or the data is not whole; 503 when reading and calculating, or one query, ran out of time.</summary>
    public static Task<(OpenedReport? Report, IResult? Refusal)> OpenAsync(
        HttpContext context, ClassReports reports, Caller caller, ReportDefinition definition, ReportFilters filters, ReportLimits limits, CancellationToken ct, int? onlyClass = null) =>
        InTimeAsync<OpenedReport>(context, definition, limits, async within =>
        {
            var (from, to) = DaysOf(context, definition, filters);
            var ask = new ClassReportAsk(GenderOf(filters.Gender) ?? definition.Made?.Gender, from, to, onlyClass);
            var result = await reports.ReadAsync(definition.Source, caller, ask, within);
            if (result.Data is not { } data)
            {
                return (null, Refused(result.NoAccess, result.Invalid));
            }

            if (definition.Made is { HasPeriod: false })
            {
                data = data with { From = null, To = null };
            }

            if (!data.Complete)
            {
                return (null, Incomplete());
            }

            var shown = ReportRunner.For(definition, data);
            var table = ReportRunner.Run(shown, data);
            within.ThrowIfCancellationRequested();
            return (new OpenedReport(shown, data, table), null);
        }, ct);

    // The dates asked for, else the days a made report was saved with, up to yesterday (UTC, as the 28 days of the others).
    private static (string? From, string? To) DaysOf(HttpContext context, ReportDefinition definition, ReportFilters filters)
    {
        var (from, to) = (filters.From, filters.To);
        if (from is not null || to is not null || definition.Made?.Days is not { } days)
        {
            return (from, to);
        }

        var today = DateOnly.FromDateTime(context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        return (ReportRunner.Day(today.AddDays(-days)), ReportRunner.Day(today.AddDays(-1)));
    }

    /// <summary>Runs <paramref name="read"/> within the report's time limit: 503 when it, or one database query, ran out of time.</summary>
    public static async Task<(T? Value, IResult? Refusal)> InTimeAsync<T>(
        HttpContext context, ReportDefinition definition, ReportLimits limits, Func<CancellationToken, Task<(T?, IResult?)>> read, CancellationToken ct)
        where T : class
    {
        using var timer = new CancellationTokenSource(limits.Time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            return await read(linked.Token);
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

    /// <summary><see cref="OpenAsync"/>, then the level, the country and the city (422 when not one of the choices, in that order) and the search.</summary>
    public static async Task<(FilteredReport? Report, IResult? Refusal)> OpenFilteredAsync(
        HttpContext context, ClassReports reports, Caller caller, ReportDefinition definition, ReportFilters filters, ReportLimits limits, CancellationToken ct)
    {
        var (report, refusal) = await OpenAsync(context, reports, caller, definition, filters, limits, ct);
        if (report is null)
        {
            return (null, refusal);
        }

        var table = report.Table;
        var (level, badLevel) = Choice("level", filters.Level, table.Levels);
        var (country, badCountry) = Choice("country", filters.Country, table.Countries);
        var (city, badCity) = Choice("city", filters.City, table.Cities);
        if ((badLevel ?? badCountry ?? badCity) is { } unknown)
        {
            return (null, unknown);
        }

        var by = new ReportNarrowing(level, Text(filters.Search), country, city);
        var lines = definition.Made is { } made ? MadeReportRunner.Lines(made, report.Data, by) : ReportRunner.Filter(table, by);
        return (new FilteredReport(report.Definition, report.Data, table, by, lines), null);
    }

    // The choice asked for, as it is spelled in the list; a value that is not in it is refused.
    private static (string? Value, IResult? Refusal) Choice(string name, string? sent, IReadOnlyList<string> choices)
    {
        var asked = Text(sent);
        var value = choices.FirstOrDefault(c => string.Equals(c, asked, StringComparison.OrdinalIgnoreCase));
        return asked is not null && value is null ? (null, Problem.Detail(StatusCodes.Status422UnprocessableEntity, "Unknown " + name)) : (value, null);
    }

    /// <summary>Records a run that answered. The search text is never passed on, only that there was one.</summary>
    public static Task RecordAsync(
        HttpContext context, Caller caller, ReportDefinition definition, string kind, int gender, string? level, bool searched, int rows, CancellationToken ct) =>
        PlatformCommands.RecordReportRunAsync(context, new ReportRun(caller.UserId, definition.Key, definition.Version, kind, gender, level, searched, rows, context.GetConnectedApp()), ct);

    /// <summary>Adds an answered run to the reader's history under <paramref name="key"/>. <paramref name="sent"/> says whether dates were chosen; <paramref name="counted"/>: its question was just counted as asked.</summary>
    public static Task KeepRunAsync(
        HttpContext context, Caller caller, string key, FilteredReport report, ReportFilters sent, CancellationToken ct, bool counted = false)
    {
        var (definition, data, by) = (report.Definition, report.Data, report.By);
        var chosen = definition.PeriodCanChange && definition.Made is not { HasPeriod: false } && (sent.From ?? sent.To) is not null;
        var run = new ReportHistoryRun(
            key, data.Gender, by.Level, by.Country, by.City, by.Search, data.From is { } from ? ReportRunner.Day(from) : null, data.To is { } to ? ReportRunner.Day(to) : null,
            chosen, report.Lines.Count, context.GetConnectedApp(), Opened: Query(context, "opened") == "1", counted);
        return ReportHistory.RecordAsync(context, caller.UserId, run, context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(), ct);
    }

    /// <summary>The signed-in reader of reports: 401 without one, 403 without access.</summary>
    public static async Task<(Caller? Caller, IResult? Refusal)> ReaderAsync(HttpContext context, ClassReports reports, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, Problem.Unauthenticated());
        }

        return await reports.MayReadAsync(caller, ct) ? (caller, null) : (null, Refused(noAccess: true, invalid: null));
    }

    /// <summary>403 without access, else the 422 of refused dates.</summary>
    public static IResult Refused(bool noAccess, string? invalid) => noAccess
        ? Problem.Detail(StatusCodes.Status403Forbidden, "You do not have permission to do that")
        : Problem.Detail(StatusCodes.Status422UnprocessableEntity, invalid!);

    // No filter helps: the level and the search apply after the read.
    private static IResult OutOfTime(HttpContext context, ReportDefinition definition)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Tsr.Reporting.Api.Domain.ReportOpening");
        LogOutOfTime(logger, definition.Key);
        return Problem.Detail(StatusCodes.Status503ServiceUnavailable, "The report could not be prepared in time. Please try again.");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The saved report {Report} could not be prepared in time")]
    private static partial void LogOutOfTime(ILogger logger, string report);

    private static string? Text(string? sent)
    {
        var text = sent?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }
}
