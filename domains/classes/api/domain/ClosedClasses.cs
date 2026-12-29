using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>The closed classes with what was recorded of each closing, newest closing first, for the deactivated-classes screen and the class lookup of a connected AI app.</summary>
internal static class ClosedClasses
{
    private const int MaxClasses = 5000;

    public static Task<List<DeactivationView.ClosedClass>> LoadAsync(NpgsqlDataSource source, CancellationToken ct) =>
        source.ListAsync(
            $"""
                select c.id as "Id", c.code as "Code", cl.name as "Level", c.gender as "Gender", t.name as "Teacher", a.details::text as "Details",
                       c.completed_on::text as "CompletedOn", c.shutdown_on::text as "ShutdownOn", c.comments::text as "Comments", c.deleted_by as "DeletedBy",
                       c.deleted_at as "DeletedAt", pu.name as "PerformedByName", du.name as "DeletedByName", a.performed_at as "PerformedAt"
                from classes.classes c
                join classes.class_levels cl on cl.id = c.class_level_id
                left join membership.v_members t on t.token = c.teacher
                left join membership.v_members du on du.token = c.deleted_by
                left join lateral (
                    select al.details, al.performed_by, al.performed_at
                    from classes.class_audit_log al
                    where al.class_id = c.id and al.action = 'deactivated'
                    order by al.performed_at desc, al.id desc
                    limit 1) a on true
                left join membership.v_members pu on pu.token = a.performed_by
                where c.status = 'I'
                order by coalesce(a.performed_at, c.deleted_at) desc nulls last, c.id desc
                limit {MaxClasses}
                """,
            row => new DeactivationView.ClosedClass(
                row.Int("Id"),
                row.TextOrNull("Code"),
                row.TextOrNull("Level"),
                row.IntOrNull("Gender"),
                row.TextOrNull("Teacher"),
                row.TextOrNull("Details"),
                ClassesRows.DateOrNull(row.TextOrNull("CompletedOn")),
                ClassesRows.DateOrNull(row.TextOrNull("ShutdownOn")),
                row.TextOrNull("Comments"),
                row.IntOrNull("DeletedBy"),
                row.InstantOrNull("DeletedAt")?.UtcDateTime,
                row.TextOrNull("PerformedByName"),
                row.TextOrNull("DeletedByName"),
                row.InstantOrNull("PerformedAt")?.UtcDateTime),
            ct);
}
