using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Membership.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Features.AdminParentLinks;

// Slice: GET /admin/parent-links?token=&page=&pageSize= -> {total, page, pageSize, items}: the parent-child links of every member, newest id first. Needs parents:manage for gents or ladies children (else 403).
// A caller who may manage one gender sees only children of that gender; both (the super admin) see all. token (a number above 0) keeps links whose parent or child token it is; anything else filters nothing.
// An item: id, parent_token, parent_name, child_token, child_name, child_gender (1 gents, 2 ladies, else 0), relationship, status, source, created_at, created_by_name, activated_at, revoked_at,
// revoked_by_name; dates Y-m-d H:i:s UTC; a name is null when nobody holds the token or the user is unknown (PHP's page shows Pending, Unknown, System, User). Revoking a listed active link is NOT built: the
// per-child cancel route only ends an unused invite. Contract: spec/api.yaml.
// PHP: web/parent_links.php, GuardiansModel::mayManageLinks and ::adminLinks. A child nobody holds is left out; a token shared by two members doubles the row (PHP's joins).
// Deviation: PHP has no paging; page is at least 1, pageSize 1 to 100 (default 50), neither is ever a 4xx, and an offset above a billion pages reads as a billion.

internal static class AdminParentLinksSlice
{
    private const int MaxPage = 1_000_000_000;
    private const int DefaultPageSize = 50;
    private const int MaxPageSize = 100;

    private sealed record Row(
        int Id,
        int? ParentToken,
        string? ParentName,
        int ChildToken,
        string? ChildName,
        string? ChildGender,
        string? Relationship,
        string Status,
        string Source,
        DateTimeOffset CreatedAt,
        string? CreatedByName,
        DateTimeOffset? ActivatedAt,
        DateTimeOffset? RevokedAt,
        string? RevokedByName);

    public static IEndpointRouteBuilder MapAdminParentLinks(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/admin/parent-links", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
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

        // The stored gender is PHP's raw text; '1' and '2' are the two genders. Null scope means both.
        var scope = managed.Gents && managed.Ladies ? null : managed.Gents ? "1" : "2";
        var token = TokenFilter(context);
        var page = Math.Min(MaxPage, Math.Max(1, QueryInt(context, "page", 1)));
        var pageSize = Math.Min(MaxPageSize, Math.Max(1, QueryInt(context, "pageSize", DefaultPageSize)));
        var offset = (page - 1) * pageSize;

        var total = (await source.ListAsync(
            $"""
            select count(*)::int as "Value"
            from membership.user_guardians ug
            join identity.v_users cu on cu.token = ug.child_token
            left join membership.member_profiles cp on cp.user_id = cu.id
            where ({scope}::text is null or cp.gender = {scope}::text)
              and ({token}::int is null or ug.parent_token = {token}::int or ug.child_token = {token}::int)
            """,
            row => row.Int("Value"),
            ct))[0];
        var rows = await source.ListAsync(
            $"""
            select ug.id as "Id", ug.parent_token as "ParentToken", pp.name as "ParentName", ug.child_token as "ChildToken", cp.name as "ChildName",
                   cp.gender::text as "ChildGender", ug.relationship::text as "Relationship", ug.status::text as "Status", ug.source::text as "Source",
                   ug.created_at as "CreatedAt", bp.name as "CreatedByName", ug.activated_at as "ActivatedAt", ug.revoked_at as "RevokedAt", rp.name as "RevokedByName"
            from membership.user_guardians ug
            join identity.v_users cu on cu.token = ug.child_token
            left join membership.member_profiles cp on cp.user_id = cu.id
            left join identity.v_users pu on pu.token = ug.parent_token
            left join membership.member_profiles pp on pp.user_id = pu.id
            left join membership.member_profiles bp on bp.user_id = ug.created_by
            left join membership.member_profiles rp on rp.user_id = ug.revoked_by
            where ({scope}::text is null or cp.gender = {scope}::text)
              and ({token}::int is null or ug.parent_token = {token}::int or ug.child_token = {token}::int)
            order by ug.id desc
            limit {pageSize} offset {offset}
            """,
            row => new Row(
                row.Int("Id"),
                row.IntOrNull("ParentToken"),
                row.TextOrNull("ParentName"),
                row.Int("ChildToken"),
                row.TextOrNull("ChildName"),
                row.TextOrNull("ChildGender"),
                row.TextOrNull("Relationship"),
                row.Text("Status"),
                row.Text("Source"),
                row.Instant("CreatedAt"),
                row.TextOrNull("CreatedByName"),
                row.InstantOrNull("ActivatedAt"),
                row.InstantOrNull("RevokedAt"),
                row.TextOrNull("RevokedByName")),
            ct);

        var items = new JsonArray();
        foreach (var row in rows)
        {
            items.Add((JsonNode)ToItem(row));
        }

        return Results.Json(new JsonObject { ["total"] = total, ["page"] = page, ["pageSize"] = pageSize, ["items"] = items }, MembershipJson.Answers.JsonObject);
    }

    private static JsonObject ToItem(Row row) => new()
    {
        ["id"] = row.Id,
        ["parent_token"] = row.ParentToken,
        ["parent_name"] = row.ParentName,
        ["child_token"] = row.ChildToken,
        ["child_name"] = row.ChildName,
        ["child_gender"] = (int)PhpValue.IntOfText(row.ChildGender ?? string.Empty),
        ["relationship"] = row.Relationship,
        ["status"] = row.Status,
        ["source"] = row.Source,
        ["created_at"] = LinkRowView.Stamp(row.CreatedAt),
        ["created_by_name"] = row.CreatedByName,
        ["activated_at"] = row.ActivatedAt is { } activated ? LinkRowView.Stamp(activated) : null,
        ["revoked_at"] = row.RevokedAt is { } revoked ? LinkRowView.Stamp(revoked) : null,
        ["revoked_by_name"] = row.RevokedByName,
    };

    // PHP: is_numeric then (int), used only above 0. A token no member can hold (above the integer range) matches nothing, so it is carried as an impossible value.
    private static int? TokenFilter(HttpContext context)
    {
        var text = LastQuery(context, "token");
        if (!PhpValue.IsNumeric(text))
        {
            return null;
        }

        var number = PhpValue.IntOfText(text);
        if (number <= 0)
        {
            return null;
        }

        return number > int.MaxValue ? int.MaxValue : (int)number;
    }

    private static long QueryInt(HttpContext context, string name, long fallback)
    {
        var text = LastQuery(context, name);
        return text.Length == 0 ? fallback : PhpValue.IntOfText(text);
    }

    private static string LastQuery(HttpContext context, string name)
    {
        var values = context.Request.Query[name];
        return values.Count == 0 ? string.Empty : values[^1] ?? string.Empty;
    }
}
