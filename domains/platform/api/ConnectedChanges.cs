using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>What an AI app proposed: for whom, through which app, the changes asked for and the lines shown, both as JSON.</summary>
public sealed record ProposedChange(int UserId, string App, string Action, string Changes, string Lines);

/// <summary>A proposal as it is found again to be made.</summary>
public sealed record StoredChange(string Action, string Changes, DateTimeOffset ProposedAt, bool Made, bool Replaced);

/// <summary>A change that was made, as super admins read it: <paramref name="By"/> is empty when the person has no name.</summary>
public sealed record MadeChange(int Id, string By, string App, DateTimeOffset MadeAt, IReadOnlyList<string> Lines);

/// <summary>One page of the made changes, newest first.</summary>
public sealed record MadeChanges(IReadOnlyList<MadeChange> Changes, int Pages);

/// <summary>
/// The record of the changes made through AI apps (<c>platform.connected_changes</c>): a proposal, and once it is made the record of it, in the same transaction as the change.
/// A line is <c>{"text", "old", "new", "members": [numbers]}</c>, and a change asked for names members in <c>token</c>, <c>lead_token</c> or <c>stand_in</c>: that is what an account deletion looks for.
/// </summary>
public static partial class ConnectedChanges
{
    public const int PageSize = 50;
    private const string Deleted = "About a member whose account was deleted";
    private const int MostOld = 10_000;

    // Advisory lock class 7400004: a proposal being written or made holds it shared, an account deletion alone.
    private const int ErasureLock = 7_400_004;

    /// <summary>
    /// First thing in a transaction that proposes or makes a change, before any other lock: no account deletion runs beside it until it ends,
    /// so that the two never wait for each other and no name is stored after the member was deleted. Held to the end, so taken before any savepoint.
    /// </summary>
    public static async Task HoldAsync(DbTx tx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ExecuteAsync($"select pg_advisory_xact_lock_shared({ErasureLock}, 0)", ct);
    }

    /// <summary>The other side of <see cref="HoldAsync"/>: an account deletion takes it before any lock on the member.</summary>
    public static async Task HoldForErasureAsync(DbTx tx, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await tx.ExecuteAsync($"select pg_advisory_xact_lock({ErasureLock}, 0)", ct);
    }

    public static async Task<int> AddAsync(DbTx tx, ProposedChange proposal, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(proposal);
        return (await tx.ScalarAsync<int>(
            $"""
            insert into platform.connected_changes (user_id, app, action, changes, lines, proposed_at)
            values ({proposal.UserId}, {proposal.App}, {proposal.Action}, {proposal.Changes}::jsonb, {proposal.Lines}::jsonb, {now})
            returning id
            """,
            ct))!.Value;
    }

    /// <summary>Locks the proposal until the transaction ends, so that of two calls one makes it. Null when this person made none by this number through this app.</summary>
    public static async Task<StoredChange?> LockAsync(DbTx tx, int id, int userId, string app, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        var rows = await tx.ListAsync(
            $"""
            select action::text as "Action", changes::text as "Changes", proposed_at as "ProposedAt", made_at is not null as "Made", replaced_at is not null as "Replaced"
            from platform.connected_changes
            where id = {id} and user_id = {userId} and app = {app}::citext
            for update
            """,
            r => new StoredChange(r.Text("Action"), r.Text("Changes"), r.Instant("ProposedAt"), r.Bool("Made"), r.Bool("Replaced")),
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>Records the proposal as made, only when these are the lines that were shown; false says they are not.</summary>
    public static async Task<bool> TryMakeAsync(DbTx tx, int id, string lines, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        return await tx.ExecuteAsync($"update platform.connected_changes set made_at = {now} where id = {id} and lines = {lines}::jsonb", ct) > 0;
    }

    /// <summary>The proposal is over without being made.</summary>
    public static async Task ReplaceAsync(DbTx tx, int id, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await tx.ExecuteAsync($"update platform.connected_changes set replaced_at = {now} where id = {id}", ct);
    }

    /// <summary>The made changes, newest first, <see cref="PageSize"/> a page.</summary>
    public static async Task<MadeChanges> ListAsync(NpgsqlDataSource source, int page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var offset = (long)(page - 1) * PageSize;
        var rows = await source.ListAsync(
            $"""
            select c.id as "Id", coalesce((select p.name::text from membership.v_members p where p.user_id = c.user_id limit 1), '') as "By",
                   c.app::text as "App", c.made_at as "MadeAt",
                   array(select l.line->>'text' from jsonb_array_elements(c.lines) with ordinality as l(line, n) order by l.n) as "Lines"
            from platform.connected_changes c
            where c.made_at is not null
            order by c.made_at desc, c.id desc
            limit {PageSize} offset {offset}
            """,
            r => new MadeChange(r.Int("Id"), PhpText.HtmlDecode(r.Text("By")), r.Text("App"), r.Instant("MadeAt"), r.TextArray("Lines")),
            ct);
        var count = await source.ScalarAsync<long>($"select count(*) from platform.connected_changes where made_at is not null", ct) ?? 0;
        return new MadeChanges(rows, (int)((count + PageSize - 1) / PageSize));
    }

    /// <summary>
    /// A proposal that was not made is kept a day, a made one 12 months. Commits at once, at most 10,000 rows a call; a delete that fails is logged and never fails the request that asked for it.
    /// </summary>
    public static async Task DeleteOldAsync(HttpContext context, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        var source = context.RequestServices.GetRequiredService<NpgsqlDataSource>();
        var (proposed, made) = (now.AddDays(-1), now.AddMonths(-12));
        try
        {
            await source.ExecuteAsync(
                $"""
                delete from platform.connected_changes where id in
                  (select id from platform.connected_changes where (made_at is null and proposed_at < {proposed}) or made_at < {made} order by id limit {MostOld})
                """,
                ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            var logger = context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("Tsr.Platform.Api.ConnectedChanges");
            if (logger is not null)
            {
                LogOldFailed(logger, e);
            }
        }
    }

    /// <summary>
    /// Account deletion: the lines that name the member and the changes asked for about them are blanked; the rest of each record stays. A change of feedback or of a class need not name the
    /// member (an item or a class goes by its number) and has exactly one line, so where a record has as many lines as changes, change n goes with line n. Run inside the caller's transaction.
    /// </summary>
    public static async Task EraseAsync(DbTx tx, int token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        await tx.ExecuteAsync(
            $"""
            update platform.connected_changes c set
              lines = (select coalesce(jsonb_agg(case when l.line->'members' @> to_jsonb({token}) then jsonb_build_object('text', {Deleted}::text, 'members', '[]'::jsonb) else l.line end order by l.n), '[]'::jsonb)
                       from jsonb_array_elements(c.lines) with ordinality as l(line, n)),
              changes = (select coalesce(jsonb_agg(case when to_jsonb({token}) in (a.asked->'token', a.asked->'lead_token', a.asked->'stand_in')
                                 or (jsonb_array_length(c.lines) = jsonb_array_length(c.changes) and c.lines->((a.n - 1)::int)->'members' @> to_jsonb({token})) then jsonb_build_object() else a.asked end order by a.n), '[]'::jsonb)
                         from jsonb_array_elements(c.changes) with ordinality as a(asked, n))
            where exists (select 1 from jsonb_array_elements(c.lines) l where l->'members' @> to_jsonb({token}))
               or exists (select 1 from jsonb_array_elements(c.changes) a where to_jsonb({token}) in (a->'token', a->'lead_token', a->'stand_in'))
            """,
            ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The old changes of connected apps could not be deleted")]
    private static partial void LogOldFailed(ILogger logger, Exception exception);
}
