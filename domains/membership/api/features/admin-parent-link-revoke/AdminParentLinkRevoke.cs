using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.AdminParentLinkRevoke;

// Slice: DELETE /admin/parent-links/{id} -> 204. Staff end one ACTIVE link of any member: status revoked, revoked_at now, revoked_by the caller. Needs parents:manage for gents or ladies children (else 403, before the id
// is looked at), then for THIS child's gender (an (int) cast of the stored text, so Male is 0; else 403); when several members hold the child's token, for the gender of each. No link, or none whose child any member holds: 404 "Link not found"; a link that is not active: 404
// "Active link not found" (the text of children-link-revoke). No event and no audit row, as PHP. Contract: spec/api.yaml.
// PHP: web/parent_links.php (revoke_id), GuardiansModel::adminRevoke. PHP answers every refusal with one message; the statuses are this API's. Order differs only in that the first gate is asked before the lookup,
// so a caller who manages no gender learns nothing about ids.

internal static class AdminParentLinkRevokeSlice
{
    private sealed record LinkRow(string Status, string? ChildGender);

    public static IEndpointRouteBuilder MapAdminParentLinkRevoke(this IEndpointRouteBuilder routes)
    {
        routes.MapDelete("/admin/parent-links/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return Problem.Unauthenticated();
        }

        var managed = await ParentLinkAdmin.ManagedAsync(permissions, caller, ct);
        if (!managed.Any)
        {
            return Refusals.NotPermitted();
        }

        var linkId = PhpValue.IntOfText(id);
        if (linkId is < 1 or > int.MaxValue)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, LinkNotFound);
        }

        var rows = await source.ListAsync(
            $"""
            select ug.status::text as "Status", p.gender::text as "ChildGender"
            from membership.user_guardians ug
            join identity.v_users cu on cu.token = ug.child_token
            left join membership.member_profiles p on p.user_id = cu.id
            where ug.id = {(int)linkId}
            order by cu.id limit {MaxHolders}
            """,
            row => new LinkRow(row.Text("Status"), row.TextOrNull("ChildGender")),
            ct);
        if (rows.Count == 0)
        {
            return Problem.Detail(StatusCodes.Status404NotFound, LinkNotFound);
        }

        if (rows[0].Status != "active")
        {
            return Problem.Detail(StatusCodes.Status404NotFound, GuardianRules.ActiveLinkNotFound);
        }

        // A token may be held by several members: the caller must manage the gender of every one of them (PHP checks whichever row comes first).
        foreach (var gender in rows.Select(row => (int)PhpValue.IntOfText(row.ChildGender ?? string.Empty)).Distinct())
        {
            if (!await permissions.CanAsync(caller, ParentLinkAdmin.ManageParents, AccessTarget.ForGender(gender), ct))
            {
                return Refusals.NotPermitted();
            }
        }

        var changed = await source.ExecuteAsync(
            $"update membership.user_guardians set status = 'revoked', revoked_at = {clock.GetUtcNow()}, revoked_by = {caller.UserId} where id = {(int)linkId} and status = 'active'",
            ct);
        return changed > 0 ? Results.NoContent() : Problem.Detail(StatusCodes.Status404NotFound, GuardianRules.ActiveLinkNotFound);
    }

    private const string LinkNotFound = "Link not found";
    private const int MaxHolders = 20;
}
