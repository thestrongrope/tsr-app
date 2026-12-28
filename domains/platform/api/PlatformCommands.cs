using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>
/// What <see cref="PlatformCommands.RecordReportRunAsync"/> stores. <paramref name="Kind"/> is view, detail, xlsx or pdf, and for a connected AI app also list, figures or ask; <paramref name="Searched"/> says a search was used, never what it was.
/// <paramref name="App"/> is the connected AI app that asked for the member, null when the member did. <paramref name="ClassId"/> is the one class a question about students was of, else null.
/// </summary>
public sealed record ReportRun(int UserId, string ReportKey, int Version, string Kind, int Gender, string? Level, bool Searched, int Rows, string? App = null, int? ClassId = null);

/// <summary>
/// The commands platform publishes to other domains (docs/specs/initial-build/fill-phase-design.md D2): public static methods that write platform's tables
/// so another domain never touches a platform table itself. Most run on the caller's transaction (a <c>DbTx</c>); the audit row and the queue worker's commands (<c>PlatformCommands.Queue.cs</c>) commit at once on their own pooled connection. Each is a few lines and takes plain values, not a record.
/// </summary>
public static partial class PlatformCommands
{
    // PHP is_privileged_roleid: ROLE_ADMIN, ROLE_GENTS_ADMIN, ROLE_LADIES_ADMIN, ROLE_CLASS_ADMIN, ROLE_FINANCE.
    private static readonly int[] PrivilegedRoles = [1, 3, 4, 5, 7];

    /// <summary>
    /// PHP <c>api_log_admin_action</c> (lib/audit.php, functions.php log_admin_page_access): one <c>admin_access_log</c> row for a caller whose role is privileged, with the request's
    /// path, method, client address, user agent and referer (cut to the column lengths, as PHP's substr; the session id is null). Fire and forget, as PHP: an audit write that fails is
    /// logged (without the request's values) and never fails the action it records. Call it outside a transaction, right after the permission check: it commits at once on its own pooled connection, taken from the data source in the request's services, so it cannot abort the caller's transaction (PostgreSQL aborts a transaction
    /// whose statement failed, which PHP's autocommit never did).
    /// </summary>
    public static async Task RecordAdminAccessAsync(HttpContext context, int userId, int token, int roleId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!PrivilegedRoles.Contains(roleId))
        {
            return;
        }

        var source = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
        var request = context.Request;
        var path = Cut(request.Path.ToUriComponent(), 255) ?? string.Empty;
        var method = Cut(request.Method, 10) ?? string.Empty;
        var ip = Cut(CallerAddress(context), 45) ?? string.Empty;
        var userAgent = Cut(request.Headers.UserAgent.ToString(), 512);
        var referer = Cut(request.Headers.Referer.ToString(), 512);
        try
        {
            await source.ExecuteAsync(
                $"""
                insert into platform.admin_access_log (user_id, token, roleid, page, method, ip, user_agent, referer, session_id)
                values ({userId}, {token}, {roleId}, {path}, {method}, {ip}, {userAgent}, {referer}, null)
                """,
                ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Tsr.Platform.Api.PlatformCommands");
            if (logger is not null)
            {
                LogAuditFailed(logger, e);
            }
        }
    }

    /// <summary>
    /// One <c>report_runs</c> row for a saved report that answered. Like the audit row it commits at once on its own pooled connection, and a write that fails is logged
    /// (no request values) and never fails the report: false says that nothing was written. Call it only after the answer is built: a refusal is not a run.
    /// </summary>
    public static async Task<bool> RecordReportRunAsync(HttpContext context, ReportRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(run);
        var source = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
        try
        {
            return await source.ExecuteAsync(
                $"""
                insert into platform.report_runs (user_id, report_key, version, kind, gender, level, searched, rows, app, class_id)
                select {run.UserId}, {run.ReportKey}, {run.Version}, {run.Kind}, {run.Gender}, {run.Level}, {run.Searched}, {run.Rows}, {run.App}, {run.ClassId}
                from identity.v_users u
                where u.id = {run.UserId} and coalesce(u.email, '') not like 'deleted-%@deleted.invalid'
                """,
                ct) > 0;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Tsr.Platform.Api.PlatformCommands");
            if (logger is not null)
            {
                LogReportRunFailed(logger, e);
            }

            return false;
        }
    }

    private const int MostOldRuns = 10_000;

    /// <summary>
    /// The rows of connected AI apps are kept 12 months (issue 535). Commits at once, at most 10,000 rows a call; the rows of the member's own runs are not touched.
    /// A delete that fails is logged and never fails the request that asked for it.
    /// </summary>
    public static async Task DeleteOldConnectedRunsAsync(HttpContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var source = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
        try
        {
            await source.ExecuteAsync(
                $"""
                delete from platform.report_runs where id in
                  (select id from platform.report_runs where app is not null and created_at < now() - interval '12 months' order by id limit {MostOldRuns})
                """,
                ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Tsr.Platform.Api.PlatformCommands");
            if (logger is not null)
            {
                LogOldRunsFailed(logger, e);
            }
        }
    }

    /// <summary>Account deletion: the member's report runs are deleted. Run inside the caller's transaction.</summary>
    public static async Task EraseReportRunsAsync(DbTx tx, int userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await tx.ExecuteAsync($"delete from platform.report_runs where user_id = {userId}", ct);
    }

    private const int RedactChunk = 1000;

    /// <summary>
    /// PHP <c>AccountDeletionModel::complete</c>: <c>delete from feedback where user_id = :user_id</c>. Feedback is free text that may name the member. Also empties the payload of every queued push that quotes it
    /// (<see cref="FeedbackNotice"/>), sent or not, and redacts its recipient: a mark in progress queues its pushes after <see cref="RedactRecipientsAsync"/> has run. The delete comes first: it waits for that mark, so its pushes are seen.
    /// The lock before it waits for a request being recorded for the member, and stops the next one until the deletion ends. Run inside the caller's transaction.
    /// </summary>
    public static async Task EraseFeedbackAsync(DbTx tx, int userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await FeedbackLock.TakeAsync(tx, userId, ct);
        var keys = await tx.ListAsync($"delete from platform.feedback where user_id = {userId} returning id", row => FeedbackNotice.DedupePrefix + row.Int("id") + ":", ct);
        foreach (var key in keys)
        {
            await tx.ExecuteAsync($"update platform.outbound_messages set payload = '{{}}', recipient = '[deleted]' where starts_with(dedupe_key::text, {key})", ct);
        }
    }

    /// <summary>
    /// PHP <c>redactQueuedMessages</c>: <c>update outbound_messages set recipient = '[deleted]' where recipient in (...)</c>. The queue has no member key, so a member's rows are found by their
    /// recipient values (mobile number, device ids); the rows stay, with the recipient redacted. Any number of recipients, as PHP (a refusal here would strand a deletion whose Firebase account is already gone); 1000 per statement. Run inside the caller's transaction.
    /// </summary>
    public static async Task RedactRecipientsAsync(DbTx tx, IReadOnlyCollection<string> recipients, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(recipients);
        foreach (var values in recipients.Chunk(RedactChunk))
        {
            await tx.ExecuteAsync($"update platform.outbound_messages set recipient = '[deleted]' where recipient = any({values}::citext[])", ct);
        }
    }

    /// <summary>
    /// PHP <c>queue_message</c> (functions.php:472, OutboundMessagesModel::enqueue): one <c>outbound_messages</c> row per non-blank recipient with status queued, on the caller's transaction. NOTHING is sent here: the push channel is
    /// drained by the notifications push-drain worker (run mode <c>--workers</c>). The dedupe key is PHP's <c>dedupeKeyFor</c>: the first 150 characters of <paramref name="dedupeKey"/>, a colon and the first 20 bytes of the SHA-256 of the recipient in hex (PHP used SHA-1: a deliberate difference, so a key PHP queued is not recognised); the unique (channel, dedupe_key) index makes a repeat a no-op.
    /// Returns the rows queued. ONE statement that starts no transaction itself: it runs on the transaction in <paramref name="tx"/>, so it commits or rolls back with its owner (the announce command; the class schedule worker opens a transaction just for this call, then claims the occurrence in another). The payload text is stored exactly as given (the column is citext).
    /// The recipients are device ids: not logged.
    /// </summary>
    public static async Task<int> QueueMessagesAsync(
        DbTx tx, string channel, IReadOnlyList<string> recipients, string payloadJson, string? dedupeKey, int? createdBy, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(recipients);
        var wanted = recipients.Select(r => r.Trim()).Where(r => r.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (wanted.Length == 0)
        {
            return 0;
        }

        var keys = wanted.Select(r => dedupeKey is null ? null : DedupeKeyFor(dedupeKey, r)).ToArray();
        return await tx.ExecuteAsync(
            $"""
            insert into platform.outbound_messages (channel, recipient, payload, dedupe_key, status, created_by)
            select {channel}, r.recipient, {payloadJson}, r.dedupe_key, 'queued', {createdBy}
            from unnest({wanted}::text[], {keys}::text[]) as r(recipient, dedupe_key)
            on conflict (channel, dedupe_key) do nothing
            """,
            ct);
    }

    private static string DedupeKeyFor(string key, string recipient) =>
        (key.Length <= 150 ? key : key[..150]) + ":" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(recipient))[..20]);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The old report runs of connected apps could not be deleted")]
    private static partial void LogOldRunsFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The report run row could not be written")]
    private static partial void LogReportRunFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The admin access log row could not be written")]
    private static partial void LogAuditFailed(ILogger logger, Exception exception);

    // Stricter than PHP's getRealIpAddr (decided 11 Nov 2026), which believes Client-IP and X-Forwarded-For as sent: the peer, or the hop our own proxy added; "" when there is no peer.
    private static string CallerAddress(HttpContext context)
    {
        var address = Tsr.Shared.Api.ClientAddress.Of(context);
        return address == Tsr.Shared.Api.ClientAddress.Unknown ? string.Empty : address;
    }

    // PHP substr to the column length; null stays null (an absent header is NULL, as PHP's `$x ? substr : null`).
    private static string? Cut(string? value, int length)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (value.Length <= length)
        {
            return value;
        }

        return char.IsHighSurrogate(value[length - 1]) ? value[..(length - 1)] : value[..length];
    }
}
