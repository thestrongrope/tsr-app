using Tsr.Shared.Api;

namespace Tsr.Access.Api;

/// <summary>
/// The commands access publishes to other domains (domains/CLAUDE.md rule 3): public static methods that write access's tables on the caller's own transaction. Plain parameters, no public records.
/// </summary>
public static class AccessCommands
{
    /// <summary>
    /// What PHP's delete of an extra student's <c>users</c> row did to <c>roleid</c> (studentlink.php:262): deletes the role row of <paramref name="userId"/>. Run inside the caller's transaction.
    /// No <c>Permissions</c> cache is cleared: <c>Permissions</c> is scoped per request and the person removed is never the caller.
    /// </summary>
    public static async Task RemoveRoleAsync(DbTx tx, int userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
        await tx.ExecuteAsync($"delete from access.user_roles where user_id = {userId}", ct);
    }

    /// <summary>
    /// The lock every write to one member's grants, role or class access rules takes first (PHP: <c>UPDATE users SET roleid = roleid</c>). Taken by a caller that must not run beside such a write
    /// (the extra-student link, which checks that no grant exists and then deletes the account). Held until the caller's transaction ends; waits at most five seconds. Callers lock several members lowest number first.
    /// </summary>
    public static async Task LockMemberAsync(DbTx tx, int token, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(token);
        await Domain.MemberLock.TakeAsync(tx, token, ct);
    }

    /// <summary>
    /// The erasure of a deleted account (issue 200): the member's memberships, standing in (by or for them), a group's lead, their places in meetings and the changes recorded about them are deleted, under the member's lock, so that an add cannot overlap it.
    /// The teams and groups themselves and the changes to them stay. Run inside the caller's transaction.
    /// </summary>
    public static async Task EraseTeamsAsync(DbTx tx, int token, CancellationToken ct)
    {
        await LockMemberAsync(tx, token, ct);
        // The rows before the changes: a write under way on one of them holds it, and its change row is then seen by the later statement.
        await tx.ExecuteAsync($"delete from access.team_members where token = {token}", ct);
        await tx.ExecuteAsync($"delete from access.team_stand_ins where token = {token} or coordinator_token = {token}", ct);
        await tx.ExecuteAsync($"delete from access.team_changes where token = {token} or for_token = {token}", ct);
        await tx.ExecuteAsync($"update access.team_groups set lead_token = null where lead_token = {token}", ct);
        await tx.ExecuteAsync($"delete from access.team_group_changes where token = {token}", ct);
        // Meetings: the person leaves every list and the lead of one; each row is written once, so that no foreign key is looked at again. The meetings stand.
        await tx.ExecuteAsync($"update access.meetings set led_by = null where led_by = {token}", ct);
        await tx.ExecuteAsync($"delete from access.meeting_people where token = {token}", ct);
        await tx.ExecuteAsync($"update access.meeting_people set stands_in_for = array_remove(stands_in_for, {token}) where stands_in_for @> array[{token}]", ct);
        await tx.ExecuteAsync($"delete from access.meeting_changes where token = {token}", ct);
    }
}
