using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>Sign-in (401) and the right (403), for every /admin/teams route: the genders the caller reaches.</summary>
internal static class TeamGuard
{
    public const string NotThatSide = "You cannot manage teams on that side";

    public static async Task<Outcome<int[]>> RequireAsync(HttpContext context, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Outcome<int[]>.Fail(StatusCodes.Status401Unauthorized, "Not authenticated");
        }

        var genders = TeamRules.GendersOf(await permissions.ScopesOfAsync(caller, TeamRules.Manage, ct));
        return genders.Length > 0 ? Outcome<int[]>.Ok(genders) : Outcome<int[]>.Fail(StatusCodes.Status403Forbidden, "You cannot manage teams");
    }
}
