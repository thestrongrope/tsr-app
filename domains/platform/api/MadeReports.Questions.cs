using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>
/// A question a member asked through an AI app: never an answer. <paramref name="Definition"/> is the JSON that reporting wrote; <paramref name="Search"/> and the dates are what was chosen besides it.
/// <paramref name="From"/> and <paramref name="To"/> are YYYY-MM-DD. A question about a student can be given a <paramref name="ShortName"/>, and <paramref name="Days"/> in place of its dates.
/// </summary>
public sealed record ReportQuestion(
    int Id, string? App, string Definition, string? Search, string? From, string? To, DateTimeOffset LastAskedAt, int Times, string? ShortName, int? Days);

public static partial class MadeReports
{
    /// <summary>
    /// Keeps a question of the member: the same one asked again is the same row, asked once more. Null for a deleted account. Only the maker lock makes the row one, and keeps a late write from outliving an erasure.
    /// </summary>
    public static async Task<int?> KeepQuestionAsync(
        NpgsqlDataSource source, int userId, string? app, string definition, string? search, string? from, string? to, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var tx = await source.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await LockAsync(tx, userId, ct);

        var ids = await tx.ListAsync(
            $"""
            update platform.report_questions set last_asked_at = {now}, times = times + 1, app = {app}
            where user_id = {userId} and definition = {definition}::jsonb and search is not distinct from {search}::citext
              and from_date is not distinct from {from}::date and to_date is not distinct from {to}::date and days is null
            returning id
            """,
            r => r.Int("id"),
            ct);
        if (ids.Count == 0)
        {
            ids = await tx.ListAsync(
                $"""
                insert into platform.report_questions (user_id, app, definition, search, from_date, to_date, first_asked_at, last_asked_at)
                select u.id, {app}, {definition}::jsonb, {search}, {from}::date, {to}::date, {now}, {now}
                from identity.v_users u where u.id = {userId} and coalesce(u.email, '') not like 'deleted-%@deleted.invalid'
                returning id
                """,
                r => r.Int("id"),
                ct);
        }

        await tx.CommitAsync(ct);
        return ids.Count == 0 ? null : ids[0];
    }

    /// <summary>The member's latest questions, newest first, at most <paramref name="count"/>.</summary>
    public static Task<List<ReportQuestion>> ListQuestionsAsync(NpgsqlDataSource source, int userId, int count, CancellationToken ct) => ReadQuestionsAsync(source, null, userId, count, ct);

    /// <summary>The question when it is the member's own, else null.</summary>
    public static async Task<ReportQuestion?> FindQuestionAsync(NpgsqlDataSource source, int id, int userId, CancellationToken ct) =>
        (await ReadQuestionsAsync(source, id, userId, 1, ct)).SingleOrDefault();

    /// <summary>The member's questions that have a short name.</summary>
    public static Task<List<ReportQuestion>> ListNamedQuestionsAsync(NpgsqlDataSource source, int userId, CancellationToken ct) =>
        ReadQuestionsAsync(source, null, userId, MaxRows, ct, named: true);

    /// <summary>
    /// Gives the member's own question a short name, and with <paramref name="days"/> that period in place of its dates. <see cref="MadeReportSaving.NameTaken"/> when a question or a report of theirs has the name,
    /// <see cref="MadeReportSaving.NotSaved"/> when there is no such question of theirs.
    /// </summary>
    public static async Task<MadeReportSaving> NameQuestionAsync(NpgsqlDataSource source, int id, int userId, string shortName, int? days, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (result, _) = await NamedAsync(async () =>
        {
            await using var tx = await source.BeginAsync(ct);
            await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
            await LockAsync(tx, userId, ct);
            if (await tx.ScalarAsync<long>($"select count(*) from platform.made_reports where user_id = {userId} and short_name = {shortName}::citext", ct) > 0)
            {
                return (MadeReportSaving.NameTaken, 0);
            }

            var changed = await tx.ExecuteAsync(
                $"""
                update platform.report_questions
                set short_name = {shortName}, days = coalesce({days}::int, days),
                    from_date = case when {days}::int is null then from_date end, to_date = case when {days}::int is null then to_date end
                where id = {id} and user_id = {userId}
                """,
                ct);
            await tx.CommitAsync(ct);
            return (changed > 0 ? MadeReportSaving.Saved : MadeReportSaving.NotSaved, id);
        });
        return result;
    }

    /// <summary>Removes a question of the member and its runs; false when there is no such one of theirs.</summary>
    public static async Task<bool> DeleteQuestionAsync(NpgsqlDataSource source, int id, int userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var tx = await source.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await LockAsync(tx, userId, ct);
        if (await tx.ExecuteAsync($"delete from platform.report_questions where id = {id} and user_id = {userId}", ct) == 0)
        {
            return false;
        }

        await tx.ExecuteAsync($"delete from platform.report_history where user_id = {userId} and report_key = 'asked-' || {id}", ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private static Task<List<ReportQuestion>> ReadQuestionsAsync(NpgsqlDataSource source, int? id, int userId, int count, CancellationToken ct, bool named = false) =>
        source.ListAsync(
            $"""
            select id as "Id", app::text as "App", definition::text as "Definition", search::text as "Search",
                   to_char(from_date, 'YYYY-MM-DD') as "From", to_char(to_date, 'YYYY-MM-DD') as "To", last_asked_at as "LastAskedAt", times as "Times",
                   short_name::text as "ShortName", days as "Days"
            from platform.report_questions
            where user_id = {userId} and ({id}::int is null or id = {id}) and (not {named} or short_name is not null)
            order by last_asked_at desc, id desc
            limit {count}
            """,
            r => new ReportQuestion(
                r.Int("Id"), r.TextOrNull("App"), r.Text("Definition"), r.TextOrNull("Search"), r.TextOrNull("From"), r.TextOrNull("To"), r.Instant("LastAskedAt"), r.Int("Times"), r.TextOrNull("ShortName"), r.IntOrNull("Days")),
            ct);
}
