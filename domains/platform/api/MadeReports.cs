using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>A report a person made, as its present version. <paramref name="MakerId"/> and <paramref name="By"/> are null once the maker's account is deleted; <paramref name="Definition"/> is the JSON that reporting wrote.</summary>
public sealed record MadeReportSaved(int Id, int? MakerId, string? By, bool Shared, int Version, string Title, string Definition);

public enum MadeReportSaving
{
    Saved,
    TooMany,
    NotSaved,
}

/// <summary>
/// The reports people make (<c>platform.made_reports</c>, a row per change in <c>platform.made_report_versions</c>). Platform keeps them, as it keeps the run log, because account deletion must reach them. What a definition means,
/// and who may make one, is reporting's. Saving and an account erasure take the same advisory lock, so a late save cannot outlive a deletion and the limit per maker is exact.
/// </summary>
public static class MadeReports
{
    private const int MakerLock = 7_400_003;
    private const int MaxRows = 20000;

    /// <summary>Saves a new private report; <see cref="MadeReportSaving.TooMany"/> when the maker has <paramref name="most"/> already, <see cref="MadeReportSaving.NotSaved"/> for a deleted account.</summary>
    public static async Task<(MadeReportSaving Result, int Id)> CreateAsync(NpgsqlDataSource source, int userId, string title, string definition, int most, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var tx = await source.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await LockAsync(tx, userId, ct);

        // Separate statements after the lock: each sees what was committed while this one waited.
        if (await tx.ScalarAsync<long>($"select count(*) from platform.made_reports where user_id = {userId}", ct) >= most)
        {
            return (MadeReportSaving.TooMany, 0);
        }

        var ids = await tx.ListAsync(
            $"""
            insert into platform.made_reports (user_id)
            select u.id from identity.v_users u where u.id = {userId} and coalesce(u.email, '') not like 'deleted-%@deleted.invalid'
            returning id
            """,
            r => r.Int("id"),
            ct);
        if (ids.Count == 0)
        {
            return (MadeReportSaving.NotSaved, 0);
        }

        await AddVersionAsync(tx, ids[0], 1, userId, title, definition, ct);
        await tx.CommitAsync(ct);
        return (MadeReportSaving.Saved, ids[0]);
    }

    /// <summary>Adds a version to the maker's own report; false when there is no such report of theirs.</summary>
    public static async Task<bool> ChangeAsync(NpgsqlDataSource source, int id, int userId, string title, string definition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var tx = await source.BeginAsync(ct);
        var versions = await tx.ListAsync(
            $"update platform.made_reports set version = version + 1, updated_at = now() where id = {id} and user_id = {userId} returning version", r => r.Int("version"), ct);
        if (versions.Count == 0)
        {
            return false;
        }

        await AddVersionAsync(tx, id, versions[0], userId, title, definition, ct);
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>Shares the report or stops sharing it: the maker's own, or with <paramref name="anyShared"/> one that is shared now. False when there is none.</summary>
    public static async Task<bool> ShareAsync(NpgsqlDataSource source, int id, int userId, bool anyShared, bool shared, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        return await source.ExecuteAsync(
            $"update platform.made_reports set shared = {shared}, updated_at = now() where id = {id} and (user_id = {userId} or ({anyShared} and shared))", ct) > 0;
    }

    /// <summary>Deletes the report and its versions: the same reports as <see cref="ShareAsync"/>.</summary>
    public static async Task<bool> DeleteAsync(NpgsqlDataSource source, int id, int userId, bool anyShared, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        return await source.ExecuteAsync($"delete from platform.made_reports where id = {id} and (user_id = {userId} or ({anyShared} and shared))", ct) > 0;
    }

    /// <summary>The report when it is the reader's own or shared, else null.</summary>
    public static async Task<MadeReportSaved?> FindAsync(NpgsqlDataSource source, int id, int userId, CancellationToken ct) =>
        (await ReadAsync(source, id, userId, ct)).SingleOrDefault();

    /// <summary>The reader's own reports and every shared one, by title.</summary>
    public static Task<List<MadeReportSaved>> ListAsync(NpgsqlDataSource source, int userId, CancellationToken ct) => ReadAsync(source, null, userId, ct);

    /// <summary>Account deletion: the member's private reports are deleted; the shared ones stay and name nobody. Run inside the caller's transaction; the locks last until it ends.</summary>
    public static async Task EraseAsync(DbTx tx, IReadOnlyCollection<int> userIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(userIds);
        int[] ids = [.. userIds.Order()];
        foreach (var id in ids)
        {
            await LockAsync(tx, id, ct);
        }

        await tx.ExecuteAsync($"delete from platform.made_reports where user_id = any({ids}) and not shared", ct);
        await tx.ExecuteAsync($"update platform.made_reports set user_id = null where user_id = any({ids})", ct);
        await tx.ExecuteAsync($"update platform.made_report_versions set changed_by = null where changed_by = any({ids})", ct);
    }

    private static Task<List<MadeReportSaved>> ReadAsync(NpgsqlDataSource source, int? id, int userId, CancellationToken ct) =>
        source.ListAsync(
            $"""
            select r.id as "Id", r.user_id as "MakerId", r.shared as "Shared", r.version as "Version", v.title::text as "Title", v.definition::text as "Definition",
                   (select p.name::text from membership.v_members p where p.user_id = r.user_id limit 1) as "By"
            from platform.made_reports r
            join platform.made_report_versions v on v.made_report_id = r.id and v.version = r.version
            where (r.user_id = {userId} or r.shared) and ({id}::int is null or r.id = {id})
            order by v.title, r.id
            limit {MaxRows}
            """,
            r => new MadeReportSaved(r.Int("Id"), r.IntOrNull("MakerId"), r.TextOrNull("By"), r.Bool("Shared"), r.Int("Version"), r.Text("Title"), r.Text("Definition")),
            ct);

    private static Task<int> AddVersionAsync(DbTx tx, int id, int version, int userId, string title, string definition, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"insert into platform.made_report_versions (made_report_id, version, title, definition, changed_by) values ({id}, {version}, {title}, {definition}::jsonb, {userId})", ct);

    private static Task<int> LockAsync(DbTx tx, int userId, CancellationToken ct) => tx.ExecuteAsync($"select pg_advisory_xact_lock({MakerLock}, {userId})", ct);
}
