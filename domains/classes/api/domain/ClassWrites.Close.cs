using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>Closing a class. The request's checks come first, then the class by its id.</summary>
internal static partial class ClassWrites
{
    internal sealed record ClassDeactivated(int ClassId, string Type, string EffectiveDate, long AuditId, int[] RemovedTokens, int DeactivatedBy);

    /// <summary>Why a class cannot be closed, with the route's status.</summary>
    internal sealed record NotClosable(int Status, string Detail);

    private sealed record Existing(int Id, string Status);

    /// <summary>The type, date and reason of the body: a field that is not text counts as ''.</summary>
    public static Result<DeactivationRules.Input> ParseClose(JsonBody body)
    {
        var reason = TextOf(body.Get("reason"));
        return reason.Contains('\0', StringComparison.Ordinal)
            ? Result.Fail<DeactivationRules.Input>("Reason must not contain NUL characters")
            : DeactivationRules.Parse(TextOf(body.Get("type")), TextOf(body.Get("effectiveDate")), reason);
    }

    public static NotClosable NotActive(long id, string status) => new(StatusCodes.Status409Conflict, $"Class #{id} is not active (status={status})");

    /// <summary>Null when the class of this id is there and active.</summary>
    public static async Task<NotClosable?> ClosableAsync(DbTx tx, long id, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""select id as "Id", status as "Status" from classes.classes where id = {id} limit 1""",
            row => new Existing(row.Int("Id"), row.Text("Status")),
            ct);
        if (rows.Count == 0)
        {
            return new NotClosable(StatusCodes.Status404NotFound, $"Class #{id} not found");
        }

        return rows[0].Status == "A" ? null : NotActive(id, rows[0].Status);
    }

    /// <summary>The audit id, or null when another request deactivated the class first. Nothing is committed.</summary>
    public static async Task<long?> CloseAsync(DbTx tx, TimeProvider clock, int classId, DeactivationRules.Input input, int admin, CancellationToken ct)
    {
        var date = input.EffectiveDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var completed = input.Type == "completed" ? date : null;
        var shutdown = input.Type == "shutdown" ? date : null;
        var changed = await tx.ExecuteAsync(
            $"""
            update classes.classes
            set status = 'I', comments = {input.Reason}, completed_on = {completed}::date, shutdown_on = {shutdown}::date,
                updated_by = {admin}, updated_at = now(), deleted_by = {admin}, deleted_at = now()
            where id = {classId} and status = 'A'
            """,
            ct);
        if (changed == 0)
        {
            return null;
        }

        var tokens = await tx.ListAsync(
            $"""select token_no as "Value" from classes.class_students where class_id = {classId} and removed_at is null and status = 'A' order by token_no""",
            row => row.Int("Value"),
            ct);
        var studentReason = DeactivationRules.StudentReason(input.Reason);
        await tx.ExecuteAsync(
            $"update classes.class_students set removed_at = now(), removed_by = {admin}, status = 'I', removed_reason = {studentReason} where class_id = {classId} and removed_at is null and status = 'A'",
            ct);
        await tx.ExecuteAsync(
            $"""
            update classes.class_schedule_topics set deleted_at = now(), deleted_by = {admin}
            where deleted_at is null and class_schedule_id in (select id from classes.class_schedules where class_id = {classId})
            """,
            ct);
        await tx.ExecuteAsync(
            $"update classes.class_schedules set deleted_at = now(), deleted_by = {admin} where class_id = {classId} and deleted_at is null", ct);

        var details = JsonSerializer.Serialize(
            new Dictionary<string, string> { ["type"] = input.Type, ["effective_date"] = date, ["reason"] = input.Reason },
            ClassesJson.Answers.StringMap);
        var auditId = await tx.ScalarAsync<long>(
            $"""
            insert into classes.class_audit_log (class_id, action, details, performed_by) values ({classId}, 'deactivated', {details}, {admin})
            returning id as "Value"
            """,
            ct) ?? throw new InvalidOperationException("The audit row returned no id.");

        await Outbox.WriteAsync(
            tx,
            "classes.class_deactivated",
            new ClassDeactivated(classId, input.Type, date, auditId, [.. tokens], admin),
            ClassesJson.Default.ClassDeactivated,
            clock,
            ct);
        return auditId;
    }

    private static string TextOf(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;
}
