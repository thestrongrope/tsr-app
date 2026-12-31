using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>
/// A coordinator's stand-in in a team (issue 200): another present member of it who is not a coordinator. It gives no right. A row ends, never deleted but with an account.
/// Every caller holds the team's row, so the positions cannot change under it.
/// </summary>
internal static class StandInStore
{
    private const string ChooseAMember = "Choose a member of this team who is not a coordinator.";
    private const string NotACoordinator = "They are not a coordinator of this team.";
    private const string Coordinator = "coordinator";

    /// <summary>The present position of a member in a team, or null when they are not in it.</summary>
    public static async Task<string?> PositionAsync(DbTx tx, int teamId, int token, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""select position::text as "Position" from access.team_members where team_id = {teamId} and token = {token} and ended_at is null""",
            row => row.Text("Position"),
            ct);
        return rows.Count == 0 ? null : rows[0];
    }

    /// <summary>Why <paramref name="token"/> is not someone whose stand-in can be chosen or removed here (404 not in the team, 422 not a coordinator), or null.</summary>
    public static async Task<Refusal?> RefuseCoordinatorAsync(DbTx tx, int teamId, int token, CancellationToken ct) =>
        await PositionAsync(tx, teamId, token, ct) switch
        {
            null => new Refusal(StatusCodes.Status404NotFound, TeamStore.NotInTeam),
            Coordinator => null,
            _ => new Refusal(StatusCodes.Status422UnprocessableEntity, NotACoordinator),
        };

    /// <summary>
    /// Makes <paramref name="standIn"/> the coordinator's stand-in, ending the one they had; the same person again writes nothing. Both members' locks first (class 6001, lowest number first),
    /// so that neither account can be deleted between the checks and the write. A <paramref name="standIn"/> of 0 stands for a choice that names nobody.
    /// </summary>
    public static async Task<Refusal?> SetAsync(DbTx tx, TimeProvider clock, int teamId, int coordinator, int standIn, int by, CancellationToken ct)
    {
        foreach (var token in new[] { coordinator, standIn }.Where(t => t > 0).Distinct().Order())
        {
            await MemberLock.TakeAsync(tx, token, ct);
        }

        if (await RefuseCoordinatorAsync(tx, teamId, coordinator, ct) is { } refusal)
        {
            return refusal;
        }

        if (await PositionAsync(tx, teamId, standIn, ct) is null or Coordinator)
        {
            return new Refusal(StatusCodes.Status422UnprocessableEntity, ChooseAMember);
        }

        var held = await tx.ScalarAsync<int>(
            $"select token from access.team_stand_ins where team_id = {teamId} and coordinator_token = {coordinator} and ended_at is null",
            ct);
        if (held == standIn)
        {
            return null;
        }

        await EndAsync(tx, clock, teamId, coordinator, null, by, ct);
        await tx.ExecuteAsync(
            $"insert into access.team_stand_ins (team_id, coordinator_token, token, added_by, added_at) values ({teamId}, {coordinator}, {standIn}, {by}, {clock.GetUtcNow()})",
            ct);
        await TeamStore.RecordAsync(tx, clock, new ChangedFact(teamId, "stand_in_set", standIn, by, coordinator), null, null, ct);
        return null;
    }

    /// <summary>
    /// Ends the live rows of a team in which <paramref name="coordinator"/> is stood in for, or <paramref name="standIn"/> stands in, one "stand_in_removed" each; how many ended.
    /// </summary>
    public static async Task<int> EndAsync(DbTx tx, TimeProvider clock, int teamId, int? coordinator, int? standIn, int by, CancellationToken ct)
    {
        var ended = await tx.ListAsync(
            $"""
            update access.team_stand_ins set ended_at = {clock.GetUtcNow()}, ended_by = {by}
            where team_id = {teamId} and ended_at is null and (coordinator_token = {coordinator} or token = {standIn})
            returning token as "Token", coordinator_token as "Coordinator"
            """,
            row => (Token: row.Int("Token"), Coordinator: row.Int("Coordinator")),
            ct);
        foreach (var (token, of) in ended)
        {
            await TeamStore.RecordAsync(tx, clock, new ChangedFact(teamId, "stand_in_removed", token, by, of), null, null, ct);
        }

        return ended.Count;
    }
}
