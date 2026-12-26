using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>One opening to record: who (a user id), to which teacher (a member token), for which class and from which saved report.</summary>
public sealed record ReportMessageOpened(int UserId, int TeacherToken, int ClassId, string ReportKey);

public enum ReportMessageResult
{
    Recorded,
    TooMany,
    NotRecorded,
}

/// <summary>Who last opened a class's message, and when. <paramref name="By"/> is null when the opener has no name.</summary>
public sealed record ReportMessageOpening(string? By, DateTimeOffset At);

/// <summary>
/// The record of the WhatsApp messages opened from the saved reports (<c>platform.report_messages</c>): never the number or the text. An opening and an account erasure take the same advisory locks in the same order
/// (the openers by user id, then the teacher by token), so the hourly limit is exact under parallel presses and a late opening cannot outlive a deletion.
/// </summary>
public static class ReportMessages
{
    private const int OpenerLock = 7_400_001;
    private const int TeacherLock = 7_400_002;
    private const int MaxRows = 20000;

    /// <summary>
    /// One transaction: the locks, the opener's openings of the last hour (at <paramref name="mostPerHour"/>, <see cref="ReportMessageResult.TooMany"/>), then the row, only while neither account is deleted
    /// (else <see cref="ReportMessageResult.NotRecorded"/>). A write that fails throws: the caller gives nothing out.
    /// </summary>
    public static async Task<ReportMessageResult> OpenAsync(NpgsqlDataSource source, ReportMessageOpened opening, int mostPerHour, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(opening);
        await using var tx = await source.BeginAsync(ct);
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await LockAsync(tx, OpenerLock, opening.UserId, ct);
        await LockAsync(tx, TeacherLock, opening.TeacherToken, ct);

        // Separate statements after the locks: each sees what was committed while this one waited.
        var opened = await tx.ScalarAsync<long>(
            $"select count(*) from platform.report_messages where user_id = {opening.UserId} and created_at > now() - interval '1 hour'", ct);
        if (opened >= mostPerHour)
        {
            return ReportMessageResult.TooMany;
        }

        var written = await tx.ExecuteAsync(
            $"""
            insert into platform.report_messages (user_id, teacher_token, class_id, report_key)
            select {opening.UserId}, {opening.TeacherToken}, {opening.ClassId}, {opening.ReportKey}
            where exists (select 1 from identity.v_users u where u.id = {opening.UserId} and coalesce(u.email, '') not like 'deleted-%@deleted.invalid')
              and exists (select 1 from identity.v_users t where t.token = {opening.TeacherToken} and coalesce(t.email, '') not like 'deleted-%@deleted.invalid')
            """,
            ct);
        if (written == 0)
        {
            return ReportMessageResult.NotRecorded;
        }

        await tx.CommitAsync(ct);
        return ReportMessageResult.Recorded;
    }

    /// <summary>
    /// The latest opening of the last 7 days of <paramref name="reportKey"/> per class of <paramref name="teacherByClass"/>, only for the teacher given there (the present one).
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, ReportMessageOpening>> LastOpenedAsync(
        NpgsqlDataSource source, string reportKey, IReadOnlyDictionary<int, int> teacherByClass, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(teacherByClass);
        int[] classes = [.. teacherByClass.Keys];
        int[] teachers = [.. classes.Select(c => teacherByClass[c])];
        var rows = await source.ListAsync(
            $"""
            select distinct on (m.class_id) m.class_id as "ClassId", p.name::text as "Name", m.created_at as "At"
            from unnest({classes}::int[], {teachers}::int[]) as asked(class_id, teacher_token)
            join platform.report_messages m on m.class_id = asked.class_id and m.teacher_token = asked.teacher_token
            left join membership.v_members p on p.user_id = m.user_id
            where m.report_key = {reportKey}::citext and m.created_at > now() - interval '7 days'
            order by m.class_id, m.created_at desc, m.id desc
            limit {MaxRows}
            """,
            r => (ClassId: r.Int("ClassId"), Opening: new ReportMessageOpening(r.TextOrNull("Name"), r.Instant("At"))),
            ct);
        return rows.ToDictionary(r => r.ClassId, r => r.Opening);
    }

    /// <summary>Account deletion: the openings by any of the member's users and those about the member as a teacher. Run inside the caller's transaction; the locks last until it ends.</summary>
    public static async Task EraseAsync(DbTx tx, IReadOnlyCollection<int> userIds, int token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(userIds);
        int[] ids = [.. userIds.Order()];
        foreach (var id in ids)
        {
            await LockAsync(tx, OpenerLock, id, ct);
        }

        await LockAsync(tx, TeacherLock, token, ct);
        await tx.ExecuteAsync($"delete from platform.report_messages where user_id = any({ids}) or teacher_token = {token}", ct);
    }

    private static Task<int> LockAsync(DbTx tx, int lockClass, int key, CancellationToken ct) => tx.ExecuteAsync($"select pg_advisory_xact_lock({lockClass}, {key})", ct);
}
