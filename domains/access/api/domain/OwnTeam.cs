using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The gate of the two own stand-in routes: no permission, the caller's own coordinatorship of a present team.</summary>
internal static class OwnTeam
{
    private const string OnlyCoordinator = "Only a coordinator of the team can choose a stand-in.";

    /// <summary>
    /// Looks for the caller's live membership, and only for a member locks the team's row and looks again: 404 "Team not found" for a team that is unknown, closed or one the caller is not a present member of (one answer), and 403 for a member who does not
    /// coordinate it. Null when the caller coordinates it.
    /// </summary>
    public static async Task<Refusal?> RefuseAsync(DbTx tx, int teamId, int token, CancellationToken ct)
    {
        if (await StandInStore.PositionAsync(tx, teamId, token, ct) is null)
        {
            return new Refusal(StatusCodes.Status404NotFound, TeamStore.NotFound);
        }

        var (_, unknown) = await TeamStore.OpenAsync(tx, teamId, [AccessEngine.GenderGents, AccessEngine.GenderLadies], ct);
        var position = unknown is null ? await StandInStore.PositionAsync(tx, teamId, token, ct) : null;
        return position switch
        {
            null => new Refusal(StatusCodes.Status404NotFound, TeamStore.NotFound),
            "coordinator" => null,
            _ => new Refusal(StatusCodes.Status403Forbidden, OnlyCoordinator),
        };
    }
}
