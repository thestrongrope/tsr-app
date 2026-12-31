using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Features.AdminTeamUpdate;

// Slice: PATCH /admin/teams/{id} {name?, gender?, parent_id?} -> {team}; parent_id null clears it, an absent field is unchanged, none of the three is 422. Sign-in (401), teams:manage (403),
// the body (422), then in one transaction: the parents' lock (when a parent or a gender is sent), the team's row, 404 outside the reach, 409 closed; a gender change needs the new side in
// the reach (403), a team that never had a member (409) and no team below it; then the parent (422). One change and one event per changed fact; nothing changed writes none. Contract: spec/api.yaml.

internal static class AdminTeamUpdateSlice
{
    private const string NothingSent = "Send a name, a gender or a parent_id.";
    private const string SideFixed = "The side cannot change once the team has had members";
    private const string ChildrenOnSide = "The side cannot change while the team has teams below it.";

    private sealed record Sent(string? Name, int? Gender, bool HasParent, int? ParentId);

    public static IEndpointRouteBuilder MapAdminTeamUpdate(this IEndpointRouteBuilder routes)
    {
        routes.MapPatch("/admin/teams/{id}", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(string id, HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (genders, refusal) = await TeamGuard.RequireAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal.ToResult();
        }

        var (body, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var sent = Read(body!);
        return sent.Refusal is not null
            ? sent.Refusal.ToResult()
            : await WriteAsync(source, clock, AdminMembers.IdOf(id), sent.Value!, context.GetCaller()!.UserId, genders!, ct);
    }

    private static Outcome<Sent> Read(JsonBody body)
    {
        if (!body.Has("name") && !body.Has("gender") && !body.Has("parent_id"))
        {
            return Outcome<Sent>.Fail(StatusCodes.Status422UnprocessableEntity, NothingSent);
        }

        var name = body.Has("name") ? TeamInput.Name(body) : default;
        var gender = body.Has("gender") ? TeamInput.Gender(body) : default;
        var parent = TeamInput.Parent(body);
        var invalid = name.Refusal ?? gender.Refusal ?? parent.Refusal;
        return invalid is not null
            ? Outcome<Sent>.Fail(invalid)
            : Outcome<Sent>.Ok(new Sent(name.Value, body.Has("gender") ? gender.Value : null, body.Has("parent_id"), parent.Value));
    }

    private static async Task<IResult> WriteAsync(NpgsqlDataSource source, TimeProvider clock, int teamId, Sent sent, int operatorId, int[] genders, CancellationToken ct)
    {
        await using var tx = await source.BeginAsync(ct);
        if (sent.HasParent || sent.Gender is not null)
        {
            await TeamStore.LockTreeAsync(tx, ct);
        }

        var (team, closedOrMissing) = await TeamStore.OpenAsync(tx, teamId, genders, ct);
        if (closedOrMissing is not null)
        {
            return closedOrMissing.ToResult();
        }

        var next = team! with
        {
            Name = sent.Name ?? team.Name,
            Gender = sent.Gender ?? team.Gender,
            ParentId = sent.HasParent ? sent.ParentId : team.ParentId,
        };
        var refused = await RefuseAsync(tx, team, next, genders, ct);
        if (refused is not null)
        {
            return refused.ToResult();
        }

        await SaveAsync(tx, clock, team, next, operatorId, ct);
        return await TeamStore.CommitAsync(tx, team.Id, genders, ct);
    }

    private static async Task<Refusal?> RefuseAsync(DbTx tx, LockedTeam team, LockedTeam next, int[] genders, CancellationToken ct)
    {
        var sideChanges = next.Gender != team.Gender;
        if (sideChanges)
        {
            if (!genders.Contains(next.Gender))
            {
                return new Refusal(StatusCodes.Status403Forbidden, TeamGuard.NotThatSide);
            }

            if (team.HasHadMembers)
            {
                return new Refusal(StatusCodes.Status409Conflict, SideFixed);
            }

            // Every present team below has the present gender, so any of them would be left on the other side.
            if (await tx.ScalarAsync<int>($"select 1 from access.teams where parent_id = {team.Id} and closed_at is null limit 1", ct) is not null)
            {
                return new Refusal(StatusCodes.Status422UnprocessableEntity, ChildrenOnSide);
            }
        }

        return next.ParentId is int parentId && (sideChanges || parentId != team.ParentId)
            ? await TeamStore.RefuseParentAsync(tx, parentId, next.Gender, team.Id, ct)
            : null;
    }

    private static async Task SaveAsync(DbTx tx, TimeProvider clock, LockedTeam team, LockedTeam next, int operatorId, CancellationToken ct)
    {
        if (!string.Equals(next.Name, team.Name, StringComparison.Ordinal))
        {
            await tx.ExecuteAsync($"update access.teams set name = {next.Name} where id = {team.Id}", ct);
            await TeamStore.RecordAsync(tx, clock, new TeamChanged(team.Id, "renamed", null, operatorId), team.Name, next.Name, ct);
        }

        if (next.Gender != team.Gender)
        {
            await tx.ExecuteAsync($"update access.teams set gender = {next.Gender} where id = {team.Id}", ct);
            await TeamStore.RecordAsync(tx, clock, new TeamChanged(team.Id, "gender_changed", null, operatorId), Text(team.Gender), Text(next.Gender), ct);
        }

        if (next.ParentId != team.ParentId)
        {
            await tx.ExecuteAsync($"update access.teams set parent_id = {next.ParentId} where id = {team.Id}", ct);
            await TeamStore.RecordAsync(tx, clock, new TeamChanged(team.Id, "parent_changed", null, operatorId), Text(team.ParentId), Text(next.ParentId), ct);
        }
    }

    private static string? Text(int? value) => value?.ToString(CultureInfo.InvariantCulture);
}
