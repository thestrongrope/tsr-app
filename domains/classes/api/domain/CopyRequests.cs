using System.Globalization;
using System.Text.Json;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// Syllabus hard copy requests (issue 400): what the five slices share. A request changes once, from open to one outcome: the update asks for the open row, so of two people closing at once the
/// second changes nothing. Each write adds a row to the class audit trail and one outbox event, in its own transaction.
/// </summary>
internal static class CopyRequests
{
    public const string RequestAction = "syllabus-copies:request";
    public const string ManageAction = "syllabus-copies:manage";
    public const string NoLongerOpen = "That request is no longer open";
    public const string NotFound = "Request not found";
    public const int MaxRows = 1000;

    /// <summary>One active syllabus item of the class's level.</summary>
    internal sealed record CopyItem(int Id, string Subject);

    /// <summary>One request, as both screens show it. The name of a person whose account was deleted is "".</summary>
    internal sealed record CopyRequest(
        int Id,
        int ClassId,
        string ClassCode,
        string Level,
        string Teacher,
        string Subject,
        int Copies,
        string? Note,
        string Status,
        string RequestedBy,
        string RequestedAt,
        string? ClosedBy,
        string? ClosedAt,
        string? ClosingNote);

    /// <summary>The teacher's screen of one class.</summary>
    internal sealed record ClassBody(int DefaultCopies, IReadOnlyList<CopyItem> Items, IReadOnlyList<CopyRequest> Requests);

    /// <summary>The audit row's details, and the event.</summary>
    internal sealed record CopiesChanged(int RequestId, int ClassId, string Subject, int Copies, string Status, int ChangedBy);

    /// <summary>May the caller handle the requests of this class? A holder for the assigned classes reaches active ones only; a holder for every class also reaches a deactivated one, so nothing is left open.</summary>
    public static bool Reaches(Reach reach, int classId)
    {
        ArgumentNullException.ThrowIfNull(reach);
        return reach.All || reach.ClassIds.Contains(classId);
    }

    /// <summary>Does the caller hold the handling right at all? A holder with no assigned class does, and sees an empty list.</summary>
    public static bool Handles(Reach reach)
    {
        ArgumentNullException.ThrowIfNull(reach);
        return reach.All || reach.AssignedOnlyIds is not null;
    }

    public static async Task<ClassBody> OfClassAsync(NpgsqlDataSource source, int classId, CancellationToken ct)
    {
        var students = await source.ScalarAsync<int>(
            $"select count(distinct token_no)::int from classes.class_students where class_id = {classId} and status = 'A' and removed_at is null", ct) ?? 0;
        var requests = await source.ListAsync(
            $"""
                select r.id as "Id", r.class_id as "ClassId", c.code as "ClassCode", coalesce(cl.name, '') as "Level", coalesce(t.name, '') as "Teacher", r.subject_name as "Subject",
                       r.copies as "Copies", r.note as "Note", r.status as "Status", coalesce(a.name, '') as "RequestedBy", r.requested_at as "RequestedAt",
                       case when r.closed_by is not null then coalesce(z.name, '') end as "ClosedBy", r.closed_at as "ClosedAt", r.closing_note as "ClosingNote"
                from classes.syllabus_copy_requests r
                join classes.classes c on c.id = r.class_id
                left join classes.class_levels cl on cl.id = c.class_level_id
                left join membership.v_members t on t.token = c.teacher
                left join membership.v_members a on a.token = r.requested_by
                left join membership.v_members z on z.token = r.closed_by
                where r.class_id = {classId}
                order by r.id desc
                limit {MaxRows}
                """,
            ReadRequest,
            ct);
        return new ClassBody(CopyRequestRules.Offered(students), await ItemsAsync(source, classId, ct), requests);
    }

    /// <summary>The requests inside the reach, open ones first, then newest first. One more than <see cref="MaxRows"/> is read, to tell a whole list from a cut one.</summary>
    public static async Task<List<CopyRequest>> InReachAsync(NpgsqlDataSource source, Reach reach, string status, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reach);
        var all = reach.All;
        var ids = reach.ClassIds.ToArray();
        return await source.ListAsync(
            $"""
                select r.id as "Id", r.class_id as "ClassId", c.code as "ClassCode", coalesce(cl.name, '') as "Level", coalesce(t.name, '') as "Teacher", r.subject_name as "Subject",
                       r.copies as "Copies", r.note as "Note", r.status as "Status", coalesce(a.name, '') as "RequestedBy", r.requested_at as "RequestedAt",
                       case when r.closed_by is not null then coalesce(z.name, '') end as "ClosedBy", r.closed_at as "ClosedAt", r.closing_note as "ClosingNote"
                from classes.syllabus_copy_requests r
                join classes.classes c on c.id = r.class_id
                left join classes.class_levels cl on cl.id = c.class_level_id
                left join membership.v_members t on t.token = c.teacher
                left join membership.v_members a on a.token = r.requested_by
                left join membership.v_members z on z.token = r.closed_by
                where ({all} or r.class_id = any({ids})) and ({status} = '' or r.status = {status}::citext)
                order by (r.status = 'open') desc, r.id desc
                limit {MaxRows + 1}
                """,
            ReadRequest,
            ct);
    }

    /// <summary>The active items of the class's level, in the syllabus's order.</summary>
    public static async Task<List<CopyItem>> ItemsAsync(NpgsqlDataSource source, int classId, CancellationToken ct)
    {
        var levels = await source.ListAsync($"""select class_level_id as "Level" from classes.classes where id = {classId} limit 1""", row => row.IntOrNull("Level"), ct);
        return levels is [int level]
            ? [.. (await SyllabusItems.ActiveOfLevelAsync(source, level, ct)).Select(i => new CopyItem(i.Id, i.SubjectName))]
            : [];
    }

    /// <summary>The class a request belongs to, or null when there is no such request.</summary>
    public static async Task<int?> ClassOfAsync(NpgsqlDataSource source, int requestId, CancellationToken ct) =>
        await source.ScalarAsync<int>($"select class_id from classes.syllabus_copy_requests where id = {requestId}", ct);

    /// <summary>Records an open request; false when that subject already has one for the class.</summary>
    public static async Task<bool> RaiseAsync(NpgsqlDataSource source, TimeProvider clock, int classId, CopyItem item, CopyRequestRules.NewCopyRequest input, int by, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(input);
        await using var tx = await source.BeginAsync(ct);
        var ids = await tx.ListAsync(
            $"""
                insert into classes.syllabus_copy_requests (class_id, syllabus_id, subject_name, copies, note, requested_by)
                values ({classId}, {item.Id}, {item.Subject}, {input.Copies}, {input.Note}, {by})
                on conflict (class_id, syllabus_id) where status = 'open' do nothing
                returning id as "Id"
                """,
            row => row.Int("Id"),
            ct);
        if (ids.Count == 0)
        {
            return false;
        }

        await RecordAsync(tx, clock, new CopiesChanged(ids[0], classId, item.Subject, input.Copies, CopyRequestRules.Open, by), ct);
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>Gives an open request its outcome; false when it is no longer open.</summary>
    public static async Task<bool> CloseAsync(NpgsqlDataSource source, TimeProvider clock, int requestId, CopyRequestRules.CloseInput outcome, int by, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        await using var tx = await source.BeginAsync(ct);
        var closed = await tx.ListAsync(
            $"""
                update classes.syllabus_copy_requests set status = {outcome.Status}, closing_note = {outcome.Note}, closed_by = {by}, closed_at = now()
                where id = {requestId} and status = 'open'
                returning class_id as "ClassId", subject_name as "Subject", copies as "Copies"
                """,
            row => new CopiesChanged(requestId, row.Int("ClassId"), row.Text("Subject"), row.Int("Copies"), outcome.Status, by),
            ct);
        if (closed.Count == 0)
        {
            return false;
        }

        await RecordAsync(tx, clock, closed[0], ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private static async Task RecordAsync(DbTx tx, TimeProvider clock, CopiesChanged change, CancellationToken ct)
    {
        var details = JsonSerializer.Serialize(change, ClassesJson.Default.CopiesChanged);
        await tx.ExecuteAsync(
            $"insert into classes.class_audit_log (class_id, action, details, performed_by) values ({change.ClassId}, 'updated', {details}, {change.ChangedBy})", ct);
        await Outbox.WriteAsync(tx, "classes.syllabus_copies_changed", change, ClassesJson.Default.CopiesChanged, clock, ct);
    }

    private static CopyRequest ReadRequest(DbRow row) => new(
        row.Int("Id"),
        row.Int("ClassId"),
        row.Text("ClassCode"),
        row.Text("Level"),
        row.Text("Teacher"),
        row.Text("Subject"),
        row.Int("Copies"),
        row.TextOrNull("Note"),
        row.Text("Status"),
        row.Text("RequestedBy"),
        Stamp(row.Instant("RequestedAt")),
        row.TextOrNull("ClosedBy"),
        row.InstantOrNull("ClosedAt") is { } closedAt ? Stamp(closedAt) : null,
        row.TextOrNull("ClosingNote"));

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
}
