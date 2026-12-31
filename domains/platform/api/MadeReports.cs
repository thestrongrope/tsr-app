using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>A report a person made, as its present version. <paramref name="MakerId"/> and <paramref name="By"/> are null once the maker's account is deleted; <paramref name="Definition"/> is the JSON that reporting wrote.</summary>
public sealed record MadeReportSaved(int Id, int? MakerId, string? By, bool Shared, int Version, string Title, string Definition, string? ShortName, string? App);

public enum MadeReportSaving
{
    Saved,
    TooMany,
    NotSaved,
    NameTaken,
    SharedNameTaken,
}

/// <summary>
/// The reports people make (<c>platform.made_reports</c>, a row per change in <c>platform.made_report_versions</c>) and the questions they asked (<c>platform.report_questions</c>). Platform keeps them, as it keeps the run log, because account deletion must reach them. What a definition means,
/// and who may make one, is reporting's. Saving and an account erasure take the same advisory lock, so a late save cannot outlive a deletion and the limit per maker is exact.
/// </summary>
public static partial class MadeReports
{
    private const int MakerLock = 7_400_003;
    private const int MaxRows = 20000;
    private const string OwnNameIndex = "uq_made_reports_user_short_name";
    private const string SharedNameIndex = "uq_made_reports_shared_short_name";
    private const string QuestionNameIndex = "uq_report_questions_user_short_name";

    /// <summary>
    /// Saves a new private report; <see cref="MadeReportSaving.TooMany"/> when the maker has <paramref name="most"/> already, <see cref="MadeReportSaving.NameTaken"/> when the maker has the short name already,
    /// <see cref="MadeReportSaving.NotSaved"/> for a deleted account. <paramref name="app"/> is the connected AI app it was saved through.
    /// </summary>
    public static Task<(MadeReportSaving Result, int Id)> CreateAsync(
        NpgsqlDataSource source, int userId, string title, string definition, int most, CancellationToken ct, string? shortName = null, string? app = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return NamedAsync(async () =>
        {
            await using var tx = await source.BeginAsync(ct);
            await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
            await LockAsync(tx, userId, ct);

            // Separate statements after the lock: each sees what was committed while this one waited.
            if (await tx.ScalarAsync<long>($"select count(*) from platform.made_reports where user_id = {userId}", ct) >= most)
            {
                return (MadeReportSaving.TooMany, 0);
            }

            if (shortName is not null && await NamesAQuestionAsync(tx, userId, shortName, ct))
            {
                return (MadeReportSaving.NameTaken, 0);
            }

            var ids = await tx.ListAsync(
                $"""
                insert into platform.made_reports (user_id, short_name, app)
                select u.id, {shortName}, {app} from identity.v_users u where u.id = {userId} and coalesce(u.email, '') not like 'deleted-%@deleted.invalid'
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
        });
    }

    /// <summary>
    /// Adds a version to the maker's own report, and with <paramref name="renamed"/> gives it <paramref name="shortName"/> (null: none). <see cref="MadeReportSaving.NotSaved"/> when there is no such report of theirs, or it is shared and
    /// <paramref name="evenShared"/> is false.
    /// </summary>
    public static async Task<MadeReportSaving> ChangeAsync(
        NpgsqlDataSource source, int id, int userId, bool evenShared, string title, string definition, CancellationToken ct, bool renamed = false, string? shortName = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (result, _) = await NamedAsync(async () =>
        {
            await using var tx = await source.BeginAsync(ct);
            if (shortName is not null && !await FreeForAReportAsync(tx, userId, shortName, ct))
            {
                return (MadeReportSaving.NameTaken, 0);
            }

            var versions = await tx.ListAsync(
                $"""
                update platform.made_reports set version = version + 1, updated_at = now(), short_name = case when {renamed} then {shortName}::citext else short_name end
                where id = {id} and user_id = {userId} and ({evenShared} or not shared) returning version
                """,
                r => r.Int("version"),
                ct);
            if (versions.Count == 0)
            {
                return (MadeReportSaving.NotSaved, 0);
            }

            await AddVersionAsync(tx, id, versions[0], userId, title, definition, ct);
            await tx.CommitAsync(ct);
            return (MadeReportSaving.Saved, id);
        });
        return result;
    }

    /// <summary>Gives the maker's own report a short name, or none. <see cref="MadeReportSaving.NotSaved"/> as for <see cref="ChangeAsync"/>.</summary>
    public static async Task<MadeReportSaving> RenameAsync(NpgsqlDataSource source, int id, int userId, bool evenShared, string? shortName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (result, _) = await NamedAsync(async () =>
        {
            await using var tx = await source.BeginAsync(ct);
            if (shortName is not null && !await FreeForAReportAsync(tx, userId, shortName, ct))
            {
                return (MadeReportSaving.NameTaken, 0);
            }

            var changed = await tx.ExecuteAsync($"update platform.made_reports set short_name = {shortName}, updated_at = now() where id = {id} and user_id = {userId} and ({evenShared} or not shared)", ct);
            await tx.CommitAsync(ct);
            return (changed > 0 ? MadeReportSaving.Saved : MadeReportSaving.NotSaved, id);
        });
        return result;
    }

    /// <summary>
    /// Shares the report or stops sharing it: the maker's own, or with <paramref name="anyShared"/> one that is shared now. <see cref="MadeReportSaving.NotSaved"/> when there is none,
    /// <see cref="MadeReportSaving.SharedNameTaken"/> when another shared report has its short name.
    /// </summary>
    public static async Task<MadeReportSaving> ShareAsync(NpgsqlDataSource source, int id, int userId, bool anyShared, bool shared, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (result, _) = await NamedAsync(async () =>
        {
            var changed = await source.ExecuteAsync(
                $"update platform.made_reports set shared = {shared}, updated_at = now() where id = {id} and (user_id = {userId} or ({anyShared} and shared))", ct);
            return (changed > 0 ? MadeReportSaving.Saved : MadeReportSaving.NotSaved, id);
        });
        return result;
    }

    /// <summary>Deletes the report and its versions: the same reports as <see cref="ShareAsync"/>.</summary>
    public static async Task<bool> DeleteAsync(NpgsqlDataSource source, int id, int userId, bool anyShared, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        await using var tx = await source.BeginAsync(ct);
        // The maker's lock first, as an erasure takes it: a run being written then finds the report gone.
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ExecuteAsync($"select pg_advisory_xact_lock({MakerLock}, user_id) from platform.made_reports where id = {id} and user_id is not null", ct);
        var makers = await tx.ListAsync(
            $"delete from platform.made_reports where id = {id} and (user_id = {userId} or ({anyShared} and shared)) returning user_id", r => r.IntOrNull("user_id"), ct);
        if (makers.Count == 0)
        {
            return false;
        }

        // The maker's runs of it go; another reader's stay, without a title.
        await tx.ExecuteAsync($"delete from platform.report_history where user_id = {makers[0]} and report_key = 'made-' || {id}", ct);
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>The report when it is the reader's own or shared, else null.</summary>
    public static async Task<MadeReportSaved?> FindAsync(NpgsqlDataSource source, int id, int userId, CancellationToken ct) =>
        (await ReadAsync(source, id, userId, ct)).SingleOrDefault();

    /// <summary>The reader's own reports and every shared one, by title.</summary>
    public static Task<List<MadeReportSaved>> ListAsync(NpgsqlDataSource source, int userId, CancellationToken ct) => ReadAsync(source, null, userId, ct);

    /// <summary>Account deletion: the member's history, questions and private reports, and everyone's questions about the member as a student (<paramref name="token"/>), are deleted; the shared reports stay and name nobody. Run inside the caller's transaction; the locks last until it ends.</summary>
    public static async Task EraseAsync(DbTx tx, IReadOnlyCollection<int> userIds, int token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(userIds);
        int[] ids = [.. userIds.Order()];
        foreach (var id in ids)
        {
            await LockAsync(tx, id, ct);
        }

        await tx.ExecuteAsync($"delete from platform.report_history where user_id = any({ids})", ct);
        await tx.ExecuteAsync($"delete from platform.report_questions where user_id = any({ids}) or definition @> jsonb_build_object('student', {token}::int)", ct);
        await tx.ExecuteAsync($"delete from platform.made_reports where user_id = any({ids}) and not shared", ct);
        await tx.ExecuteAsync($"update platform.made_reports set user_id = null where user_id = any({ids})", ct);
        await tx.ExecuteAsync($"update platform.made_report_versions set changed_by = null where changed_by = any({ids})", ct);
    }

    private static Task<List<MadeReportSaved>> ReadAsync(NpgsqlDataSource source, int? id, int userId, CancellationToken ct) =>
        source.ListAsync(
            $"""
            select r.id as "Id", r.user_id as "MakerId", r.shared as "Shared", r.version as "Version", v.title::text as "Title", v.definition::text as "Definition",
                   r.short_name::text as "ShortName", r.app::text as "App",
                   (select p.name::text from membership.v_members p where p.user_id = r.user_id limit 1) as "By"
            from platform.made_reports r
            join platform.made_report_versions v on v.made_report_id = r.id and v.version = r.version
            where (r.user_id = {userId} or r.shared) and ({id}::int is null or r.id = {id})
            order by v.title, r.id
            limit {MaxRows}
            """,
            r => new MadeReportSaved(
                r.Int("Id"), r.IntOrNull("MakerId"), r.TextOrNull("By"), r.Bool("Shared"), r.Int("Version"), r.Text("Title"), r.Text("Definition"), r.TextOrNull("ShortName"), r.TextOrNull("App")),
            ct);

    // The unique indexes decide who gets a short name, also between two requests at once.
    private static async Task<(MadeReportSaving Result, int Id)> NamedAsync(Func<Task<(MadeReportSaving, int)>> write)
    {
        try
        {
            return await write();
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation && e.ConstraintName is OwnNameIndex or SharedNameIndex or QuestionNameIndex)
        {
            return (e.ConstraintName == SharedNameIndex ? MadeReportSaving.SharedNameTaken : MadeReportSaving.NameTaken, 0);
        }
    }

    private static Task<int> AddVersionAsync(DbTx tx, int id, int version, int userId, string title, string definition, CancellationToken ct) =>
        tx.ExecuteAsync(
            $"insert into platform.made_report_versions (made_report_id, version, title, definition, changed_by) values ({id}, {version}, {title}, {definition}::jsonb, {userId})", ct);

    // One person's short names are unique across reports and questions: each side looks at the other under the maker lock, and each table's own index keeps its own.
    private static async Task<bool> FreeForAReportAsync(DbTx tx, int userId, string shortName, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await LockAsync(tx, userId, ct);
        return !await NamesAQuestionAsync(tx, userId, shortName, ct);
    }

    private static async Task<bool> NamesAQuestionAsync(DbTx tx, int userId, string shortName, CancellationToken ct) =>
        await tx.ScalarAsync<long>($"select count(*) from platform.report_questions where user_id = {userId} and short_name = {shortName}::citext", ct) > 0;

    internal static Task<int> LockAsync(DbTx tx, int userId, CancellationToken ct) => tx.ExecuteAsync($"select pg_advisory_xact_lock({MakerLock}, {userId})", ct);
}
