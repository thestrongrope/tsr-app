using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Identity.Api.Domain;

/// <summary>What an AI app asked for, kept until the person answers.</summary>
internal sealed record SignInRequest(string App, string RedirectUri, string? State, string CodeChallenge);

/// <summary>A request that was just taken for an answer: what is needed to send the person back.</summary>
internal sealed record TakenRequest(string App, string RedirectUri, string? State);

/// <summary>What the person ticked on the Allow page.</summary>
internal sealed record Consents(bool Changes, bool Feedback, bool Mcqs);

/// <summary>The connection an access key belongs to, and its member.</summary>
internal sealed record LiveConnection(int Id, string App, int UserId, int Token, bool Changes, bool Feedback, bool Mcqs);

/// <summary>A connection as the lists show it; <c>Person</c> is filled for the super admin's list only.</summary>
internal sealed record ConnectionRow(int Id, string App, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt, string? Person);

/// <summary>
/// The statements of the connector. Keys are looked up by their hash. A request, a code and a renewal key are each consumed by one statement,
/// so of two calls at once one wins. Times come from the caller's clock.
/// </summary>
internal static class AppConnections
{
    public static readonly TimeSpan RequestLife = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan CodeLife = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan AccessLife = TimeSpan.FromHours(1);
    public static readonly TimeSpan IdleLife = TimeSpan.FromDays(90);

    // Two windows of one app can send the same renewal key; after this an old one means a copy of it is about.
    private static readonly TimeSpan RenewalGrace = TimeSpan.FromSeconds(60);

    // A used code is kept this long after it is over, so that a second use still ends its connection.
    private static readonly TimeSpan KeptAfterExpiry = TimeSpan.FromDays(1);

    private const int SweepLimit = 500;
    private const int ListLimit = 100;
    private const int AdminListLimit = 1000;

    public static Task AddRequestAsync(NpgsqlDataSource source, string key, SignInRequest request, DateTimeOffset now, CancellationToken ct) =>
        source.ExecuteAsync(
            $"""
            insert into identity.app_connection_keys (key_hash, kind, app, redirect_uri, state, code_challenge, expires_at)
            values ({ConnectorKeys.Hash(key)}, 'request', {request.App}, {request.RedirectUri}, {request.State}::text, {request.CodeChallenge}, {now + RequestLife})
            """,
            ct);

    /// <summary>Removes keys that are long over, a bounded number at a time.</summary>
    public static Task SweepAsync(NpgsqlDataSource source, DateTimeOffset now, CancellationToken ct) =>
        source.ExecuteAsync(
            $"""
            delete from identity.app_connection_keys where key_hash in (
                select key_hash from identity.app_connection_keys where expires_at < {now - KeptAfterExpiry} limit {SweepLimit})
            """,
            ct);

    /// <summary>The app of a request that can still be answered, or null.</summary>
    public static async Task<string?> RequestedAppAsync(NpgsqlDataSource source, string key, DateTimeOffset now, CancellationToken ct) =>
        (await source.ListAsync(
            $"""
            select app::text as "App" from identity.app_connection_keys
            where key_hash = {ConnectorKeys.Hash(key)} and kind = 'request' and used_at is null and expires_at > {now}
            """,
            row => row.Text("App"),
            ct)).FirstOrDefault();

    /// <summary>Takes a request for an answer: it can be taken once. Null when it is unknown, used, over, or its app is not on the list.</summary>
    public static async Task<TakenRequest?> ConsumeRequestAsync(DbTx tx, string key, string[] listed, DateTimeOffset now, CancellationToken ct) =>
        (await tx.ListAsync(
            $"""
            update identity.app_connection_keys set used_at = {now}
            where key_hash = {ConnectorKeys.Hash(key)} and kind = 'request' and used_at is null and expires_at > {now} and app::text = any({listed})
            returning app::text as "App", redirect_uri::text as "RedirectUri", state::text as "State"
            """,
            row => new TakenRequest(row.Text("App"), row.Text("RedirectUri"), row.TextOrNull("State")),
            ct)).FirstOrDefault();

    /// <summary>A new connection of the member with its one-time code, which carries over the request's return address and challenge.</summary>
    public static async Task AddConnectionAsync(DbTx tx, int userId, string code, string requestKey, string app, Consents consents, DateTimeOffset now, CancellationToken ct)
    {
        var id = await tx.ScalarAsync<int>(
            $"""
            insert into identity.app_connections (user_id, app, created_at, changes_allowed_at, feedback_allowed_at, mcqs_allowed_at)
            values ({userId}, {app}, {now}, case when {consents.Changes} then {now}::timestamptz end, case when {consents.Feedback} then {now}::timestamptz end,
                    case when {consents.Mcqs} then {now}::timestamptz end)
            returning id as "Value"
            """,
            ct) ?? throw new InvalidOperationException("Insert returned no id");
        await tx.ExecuteAsync(
            $"""
            insert into identity.app_connection_keys (key_hash, kind, connection_id, redirect_uri, code_challenge, expires_at)
            select {ConnectorKeys.Hash(code)}, 'code', {id}, redirect_uri, code_challenge, {now + CodeLife}
            from identity.app_connection_keys where key_hash = {ConnectorKeys.Hash(requestKey)}
            """,
            ct);
    }

    /// <summary>Uses a code, once: the app, the return address and the verifier must be those of the sign-in. Its connection, or null.</summary>
    public static Task<int?> ConsumeCodeAsync(DbTx tx, string code, string app, string redirect, string challenge, DateTimeOffset now, CancellationToken ct) =>
        tx.ScalarAsync<int>(
            $"""
            update identity.app_connection_keys k set used_at = {now}
            from identity.app_connections c
            where k.key_hash = {ConnectorKeys.Hash(code)} and k.kind = 'code' and k.used_at is null and k.expires_at > {now}
              and k.redirect_uri::text = {redirect} and k.code_challenge::text = {challenge}
              and c.id = k.connection_id and c.app::text = {app} and c.ended_at is null
            returning k.connection_id as "Value"
            """,
            ct);

    /// <summary>Uses a renewal key of a live connection: once, or again within a minute; a <paramref name="kept"/> one any time, and it then lasts longer. Its connection, or null.</summary>
    public static Task<int?> ConsumeRenewalAsync(DbTx tx, string renewal, string app, bool kept, DateTimeOffset now, CancellationToken ct) =>
        tx.ScalarAsync<int>(
            $"""
            update identity.app_connection_keys k set used_at = case when {kept} then null else coalesce(k.used_at, {now}) end,
                expires_at = case when {kept} then {now + IdleLife} else k.expires_at end
            from identity.app_connections c
            where k.key_hash = {ConnectorKeys.Hash(renewal)} and k.kind = 'renewal' and k.expires_at > {now} and (k.used_at is null or k.used_at > {now - RenewalGrace})
              and c.id = k.connection_id and c.app::text = {app} and c.ended_at is null and coalesce(c.last_used_at, c.created_at) > {now - IdleLife}
            returning k.connection_id as "Value"
            """,
            ct);

    /// <summary>Ends the connection of a code that was used before, or of a renewal key used more than a minute ago.</summary>
    public static Task EndIfReusedAsync(NpgsqlDataSource source, string key, DateTimeOffset now, CancellationToken ct) =>
        source.ExecuteAsync(
            $"""
            update identity.app_connections c set ended_at = {now}
            from identity.app_connection_keys k
            where k.key_hash = {ConnectorKeys.Hash(key)} and c.id = k.connection_id and c.ended_at is null
              and ((k.kind = 'code' and k.used_at is not null) or (k.kind = 'renewal' and k.used_at <= {now - RenewalGrace}))
            """,
            ct);

    /// <summary>A new access key, and a new renewal key unless the app keeps the one it has (null).</summary>
    public static async Task AddKeysAsync(DbTx tx, int connectionId, string access, string? renewal, DateTimeOffset now, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"""
            insert into identity.app_connection_keys (key_hash, kind, connection_id, expires_at)
            values ({ConnectorKeys.Hash(access)}, 'access', {connectionId}, {now + AccessLife})
            """,
            ct);
        if (renewal is not null)
        {
            await tx.ExecuteAsync(
                $"""
                insert into identity.app_connection_keys (key_hash, kind, connection_id, expires_at)
                values ({ConnectorKeys.Hash(renewal)}, 'renewal', {connectionId}, {now + IdleLife})
                """,
                ct);
        }
    }

    /// <summary>The live connection of an access key, or null.</summary>
    public static async Task<LiveConnection?> FindAsync(NpgsqlDataSource source, string access, DateTimeOffset now, CancellationToken ct) =>
        (await source.ListAsync(
            $"""
            select c.id as "Id", c.app::text as "App", u.id as "UserId", u.token as "Token", c.changes_allowed_at is not null as "Changes", c.feedback_allowed_at is not null as "Feedback",
                   c.mcqs_allowed_at is not null as "Mcqs"
            from identity.app_connection_keys k
            join identity.app_connections c on c.id = k.connection_id
            join identity.users u on u.id = c.user_id
            where k.key_hash = {ConnectorKeys.Hash(access)} and k.kind = 'access' and k.expires_at > {now}
              and c.ended_at is null and coalesce(c.last_used_at, c.created_at) > {now - IdleLife}
            """,
            row => new LiveConnection(row.Int("Id"), row.Text("App"), row.Int("UserId"), row.Int("Token"), row.Bool("Changes"), row.Bool("Feedback"), row.Bool("Mcqs")),
            ct)).FirstOrDefault();

    /// <summary>Records the use, at most once a minute.</summary>
    public static Task TouchAsync(NpgsqlDataSource source, int id, DateTimeOffset now, CancellationToken ct) =>
        source.ExecuteAsync(
            $"update identity.app_connections set last_used_at = {now} where id = {id} and (last_used_at is null or last_used_at < {now - TimeSpan.FromMinutes(1)})",
            ct);

    /// <summary>The member's connections that are not over, newest first.</summary>
    public static Task<List<ConnectionRow>> ListAsync(NpgsqlDataSource source, int userId, DateTimeOffset now, CancellationToken ct) =>
        source.ListAsync(
            $"""
            select id as "Id", app::text as "App", created_at as "CreatedAt", last_used_at as "LastUsedAt", null::text as "Person"
            from identity.app_connections
            where user_id = {userId} and ended_at is null and coalesce(last_used_at, created_at) > {now - IdleLife}
            order by id desc
            limit {ListLimit}
            """,
            Read,
            ct);

    /// <summary>Everyone's connections that are not over, newest first.</summary>
    public static Task<List<ConnectionRow>> ListAllAsync(NpgsqlDataSource source, DateTimeOffset now, CancellationToken ct) =>
        source.ListAsync(
            $"""
            select c.id as "Id", c.app::text as "App", c.created_at as "CreatedAt", c.last_used_at as "LastUsedAt", coalesce(m.name, '')::text as "Person"
            from identity.app_connections c
            left join membership.v_members m on m.user_id = c.user_id
            where c.ended_at is null and coalesce(c.last_used_at, c.created_at) > {now - IdleLife}
            order by c.id desc
            limit {AdminListLimit}
            """,
            Read,
            ct);

    /// <summary>Ends a connection; with <paramref name="userId"/>, only that member's. False when there was none to end.</summary>
    public static async Task<bool> EndAsync(NpgsqlDataSource source, int id, int? userId, DateTimeOffset now, CancellationToken ct) =>
        await source.ExecuteAsync(
            $"update identity.app_connections set ended_at = {now} where id = {id} and ended_at is null and ({userId}::int is null or user_id = {userId}::int)",
            ct) > 0;

    /// <summary>Account deletion: the connections of these users, and with them their keys (the users row itself stays, anonymised).</summary>
    public static Task EraseAsync(DbTx tx, int[] userIds, CancellationToken ct) =>
        tx.ExecuteAsync($"delete from identity.app_connections where user_id = any({userIds})", ct);

    private static ConnectionRow Read(DbRow row) =>
        new(row.Int("Id"), row.Text("App"), row.Instant("CreatedAt"), row.InstantOrNull("LastUsedAt"), row.TextOrNull("Person"));
}
