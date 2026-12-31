using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>
/// A run as it is recorded: the report's key, the filters and the dates used (YYYY-MM-DD), whether they were chosen, and the number of rows. <paramref name="App"/> is the connected AI app, null for TSR.
/// <paramref name="Opened"/>: a report page was opened, so the run is never merged. <paramref name="Counted"/>: the question of an <c>asked-</c> key was just counted as asked.
/// </summary>
public sealed record ReportHistoryRun(
    string Key, int Gender, string? Level, string? Country, string? City, string? Search, string? From, string? To, bool DatesChosen, int Rows, string? App,
    bool Opened = false, bool Counted = false);

/// <summary>A run of a person's history as it is read.</summary>
public sealed record ReportHistoryRow(
    long Id, DateTimeOffset RanAt, string? App, int Gender, string? Level, string? Country, string? City, string? Search, string? From, string? To, bool DatesChosen, int Rows);

/// <summary>
/// One report of a person's history. <paramref name="Last"/> is null when it holds no run. For an <c>asked-</c> key <paramref name="Question"/> is its question, and the count and the last date are the question's.
/// </summary>
public sealed record ReportHistoryItem(string Key, DateTimeOffset LastRunAt, int Times, ReportHistoryRow? Last, ReportQuestion? Question);

/// <summary>
/// The runs of each person's reports (<c>platform.report_history</c>, issue 621): the filters, never the rows. Platform keeps them, as the questions, because account deletion must reach them.
/// Writing and removing take the maker lock of <see cref="MadeReports"/>, so a late run cannot outlive a removal or an erasure. Nothing typed into a filter is logged.
/// </summary>
public static partial class ReportHistory
{
    private const int LongestSearch = 100;

    /// <summary>
    /// Records a run of the person at <paramref name="now"/>. In TSR, a change of filters within a minute of the last run of the same report replaces that run, unless the report was opened anew.
    /// Nothing is written for a deleted account, a report or question that is gone, or a search longer than a class or a name (the connector takes no longer one). A write that fails is logged and never fails the report.
    /// </summary>
    public static async Task RecordAsync(HttpContext context, int userId, ReportHistoryRun run, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(run);
        if (run.Search?.Length > LongestSearch)
        {
            return;
        }

        var source = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
        try
        {
            await WriteAsync(source, userId, run, now, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Tsr.Platform.Api.ReportHistory");
            if (logger is not null)
            {
                LogFailed(logger, e);
            }
        }
    }

    /// <summary>The person's history, one entry for each report, the latest first, at most <paramref name="count"/>; with <paramref name="key"/> only that entry. A kept question is an entry also without a run.</summary>
    public static Task<List<ReportHistoryItem>> EntriesAsync(NpgsqlDataSource source, int userId, int count, CancellationToken ct, string? key = null) =>
        source.ListAsync(
            $"""
            with entry as (
                select report_key::text as key, max(ran_at) as last_at, count(*)::int as times from platform.report_history
                where user_id = {userId} and not starts_with(report_key::text, 'asked-') group by report_key::text
                union all
                select 'asked-' || id, last_asked_at, times from platform.report_questions where user_id = {userId}
            )
            select e.key as "Key", e.last_at as "LastAt", e.times as "Total",
                   h.id as "Id", h.ran_at as "RanAt", h.app::text as "App", h.gender::int as "Gender", h.level::text as "Level", h.country::text as "Country", h.city::text as "City",
                   h.search::text as "Search", to_char(h.from_date, 'YYYY-MM-DD') as "From", to_char(h.to_date, 'YYYY-MM-DD') as "To", h.dates_chosen as "DatesChosen", h.rows as "Rows",
                   q.id as "QuestionId", q.app::text as "QuestionApp", q.definition::text as "Definition", q.search::text as "QuestionSearch",
                   to_char(q.from_date, 'YYYY-MM-DD') as "QuestionFrom", to_char(q.to_date, 'YYYY-MM-DD') as "QuestionTo", q.short_name::text as "ShortName", q.days as "Days"
            from entry e
            left join lateral (
                select * from platform.report_history r where r.user_id = {userId} and r.report_key = e.key::citext order by r.ran_at desc, r.id desc limit 1) h on true
            left join platform.report_questions q on q.user_id = {userId} and 'asked-' || q.id = e.key
            where {key}::text is null or e.key = {key}::text
            order by e.last_at desc, h.id desc nulls last, q.id desc, e.key
            limit {count}
            """,
            ItemOf,
            ct);

    /// <summary>When each report the person made was last run by them and how often, by its key; one never run is left out.</summary>
    public static async Task<Dictionary<string, (DateTimeOffset LastRunAt, int Times)>> OfMadeAsync(NpgsqlDataSource source, int userId, CancellationToken ct)
    {
        var made = await source.ListAsync(
            $"""
            select h.report_key::text as "Key", max(h.ran_at) as "LastAt", count(*)::int as "Total"
            from platform.made_reports r join platform.report_history h on h.user_id = r.user_id and h.report_key = ('made-' || r.id)::citext
            where r.user_id = {userId}
            group by h.report_key::text
            """,
            r => (Key: r.Text("Key"), LastAt: r.Instant("LastAt"), Times: r.Int("Total")),
            ct);
        return made.ToDictionary(m => m.Key, m => (m.LastAt, m.Times));
    }

    /// <summary>The person's runs of one report, the latest first, at most <paramref name="count"/>.</summary>
    public static Task<List<ReportHistoryRow>> RunsAsync(NpgsqlDataSource source, int userId, string key, int count, CancellationToken ct) =>
        source.ListAsync(
            $"""
            select id as "Id", ran_at as "RanAt", app::text as "App", gender::int as "Gender", level::text as "Level", country::text as "Country", city::text as "City",
                   search::text as "Search", to_char(from_date, 'YYYY-MM-DD') as "From", to_char(to_date, 'YYYY-MM-DD') as "To", dates_chosen as "DatesChosen", rows as "Rows"
            from platform.report_history
            where user_id = {userId} and report_key = {key}::citext
            order by ran_at desc, id desc
            limit {count}
            """,
            RowOf,
            ct);

    /// <summary>Removes the person's entry: its runs, and for an <c>asked-</c> key the question. False when they have none.</summary>
    public static async Task<bool> RemoveAsync(NpgsqlDataSource source, int userId, string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var tx = await source.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await MadeReports.LockAsync(tx, userId, ct);
        var removed = await tx.ExecuteAsync($"delete from platform.report_history where user_id = {userId} and report_key = {key}::citext", ct);
        removed += await tx.ExecuteAsync($"delete from platform.report_questions where user_id = {userId} and 'asked-' || id = {key}", ct);
        await tx.CommitAsync(ct);
        return removed > 0;
    }

    /// <summary>Removes one run of the person's; false when they have no such run of that report.</summary>
    public static async Task<bool> RemoveRunAsync(NpgsqlDataSource source, int userId, string key, long id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        return await source.ExecuteAsync($"delete from platform.report_history where id = {id} and user_id = {userId} and report_key = {key}::citext", ct) > 0;
    }

    // Every column is read once on every row, so both parts are read whole before it is known which of them the row has.
    private static ReportHistoryItem ItemOf(DbRow r)
    {
        var (key, lastAt, times) = (r.Text("Key"), r.Instant("LastAt"), r.Int("Total"));
        var (id, ranAt, app, gender, level) = (r.LongOrNull("Id"), r.InstantOrNull("RanAt"), r.TextOrNull("App"), r.IntOrNull("Gender"), r.TextOrNull("Level"));
        var (country, city, search, from, to) = (r.TextOrNull("Country"), r.TextOrNull("City"), r.TextOrNull("Search"), r.TextOrNull("From"), r.TextOrNull("To"));
        var (chosen, rows) = (r.BoolOrNull("DatesChosen"), r.IntOrNull("Rows"));
        var run = id is null ? null : new ReportHistoryRow(id.Value, ranAt!.Value, app, gender!.Value, level, country, city, search, from, to, chosen!.Value, rows!.Value);

        var (number, askedIn, definition, asked) = (r.IntOrNull("QuestionId"), r.TextOrNull("QuestionApp"), r.TextOrNull("Definition"), r.TextOrNull("QuestionSearch"));
        var (askedFrom, askedTo, shortName, days) = (r.TextOrNull("QuestionFrom"), r.TextOrNull("QuestionTo"), r.TextOrNull("ShortName"), r.IntOrNull("Days"));
        var question = number is null ? null : new ReportQuestion(number.Value, askedIn, definition!, asked, askedFrom, askedTo, lastAt, times, shortName, days);
        return new ReportHistoryItem(key, lastAt, times, run, question);
    }

    private static ReportHistoryRow RowOf(DbRow r) => new(
        r.Long("Id"), r.Instant("RanAt"), r.TextOrNull("App"), r.Int("Gender"), r.TextOrNull("Level"), r.TextOrNull("Country"), r.TextOrNull("City"), r.TextOrNull("Search"),
        r.TextOrNull("From"), r.TextOrNull("To"), r.Bool("DatesChosen"), r.Int("Rows"));

    private static async Task WriteAsync(NpgsqlDataSource source, int userId, ReportHistoryRun run, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        // Short, so that a report is not held up.
        await tx.ExecuteAsync($"set local lock_timeout = '2s'", ct);
        await MadeReports.LockAsync(tx, userId, ct);

        // Looked at under the lock, so that a run cannot outlive the removal of its question or report.
        var gone = await tx.ScalarAsync<bool>(
            $"""
            select (starts_with({run.Key}, 'asked-') and not exists (select 1 from platform.report_questions where user_id = {userId} and 'asked-' || id = {run.Key}))
                or (starts_with({run.Key}, 'made-') and not exists (select 1 from platform.made_reports where 'made-' || id = {run.Key}))
            """,
            ct);
        if (gone == true)
        {
            return;
        }

        if (run is { App: null, Opened: false } && await ReplaceAsync(tx, userId, run, now, ct) > 0)
        {
            await tx.CommitAsync(ct);
            return;
        }

        var added = await tx.ExecuteAsync(
            $"""
            insert into platform.report_history (user_id, report_key, gender, level, country, city, search, from_date, to_date, dates_chosen, rows, app, ran_at)
            select u.id, {run.Key}, {run.Gender}, {run.Level}, {run.Country}, {run.City}, {run.Search}, {run.From}::date, {run.To}::date, {run.DatesChosen}, {run.Rows}, {run.App}, {now}
            from identity.v_users u where u.id = {userId} and coalesce(u.email, '') not like 'deleted-%@deleted.invalid'
            """,
            ct);
        if (added > 0 && !run.Counted)
        {
            await tx.ExecuteAsync($"update platform.report_questions set times = times + 1, last_asked_at = {now} where user_id = {userId} and 'asked-' || id = {run.Key}", ct);
        }

        await tx.CommitAsync(ct);
    }

    // The filters are still being changed: the last run, if made in TSR within a minute with other filters, becomes this one. Dates are a filter only when they were chosen.
    private static Task<int> ReplaceAsync(DbTx tx, int userId, ReportHistoryRun run, DateTimeOffset now, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"""
            update platform.report_history h
            set gender = {run.Gender}, level = {run.Level}, country = {run.Country}, city = {run.City}, search = {run.Search},
                from_date = {run.From}::date, to_date = {run.To}::date, dates_chosen = {run.DatesChosen}, rows = {run.Rows}, ran_at = {now}
            where h.id = (select id from platform.report_history where user_id = {userId} and report_key = {run.Key}::citext order by ran_at desc, id desc limit 1)
              and h.app is null and h.ran_at >= {now.AddMinutes(-1)}
              and (h.gender <> {run.Gender} or h.level is distinct from {run.Level}::citext or h.country is distinct from {run.Country}::citext
                   or h.city is distinct from {run.City}::citext or h.search::text is distinct from {run.Search} or h.dates_chosen <> {run.DatesChosen}
                   or ({run.DatesChosen} and (h.from_date is distinct from {run.From}::date or h.to_date is distinct from {run.To}::date)))
            """,
            ct);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A run could not be written to the history")]
    private static partial void LogFailed(ILogger logger, Exception error);
}
