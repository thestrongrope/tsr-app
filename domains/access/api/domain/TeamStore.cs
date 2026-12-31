using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>A team as a write sees it, its row locked. <paramref name="ParentId"/> is the present parent only: a closed one counts as none.</summary>
internal sealed record LockedTeam(int Id, string Name, int Gender, int? ParentId, bool HasHadMembers);

/// <summary>Reading and locking teams, and the record of a change. Member names come from membership's published view.</summary>
internal static class TeamStore
{
    public const string NotInTeam = "They are not in this team";
    private const string NotFound = "Team not found";
    private const string Closed = "This team is closed";
    private const string BadParent = "The parent must be a present team on the same side.";
    private const string BelowItself = "A team cannot be under itself or a team below it.";
    private const int TreeLockClass = 6002;
    private const int MaxTeams = 1000;
    private const int MaxMemberships = 10000;

    /// <summary>One lock for the parents of all teams: taken before any team row, by every write that sets a parent or a gender, so two changes cannot make a cycle between them.</summary>
    public static async Task LockTreeAsync(DbTx tx, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await tx.ExecuteAsync($"select pg_advisory_xact_lock({TreeLockClass}, 0)", ct);
    }

    /// <summary>Locks the team's row, then 404 when it is unknown or outside the reach (the same answer), then 409 when it is closed.</summary>
    public static async Task<Outcome<LockedTeam>> OpenAsync(DbTx tx, int teamId, int[] genders, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        var rows = await tx.ListAsync(
            $"""
            select t.id as "Id", t.name as "Name", t.gender as "Gender",
                   (select p.id from access.teams p where p.id = t.parent_id and p.closed_at is null) as "ParentId",
                   exists(select 1 from access.team_members m where m.team_id = t.id) as "HasHadMembers",
                   t.closed_at is not null as "Closed"
            from access.teams t
            where t.id = {teamId} and t.gender = any({genders})
            for update of t
            """,
            row => (Team: new LockedTeam(row.Int("Id"), row.Text("Name"), row.Int("Gender"), row.IntOrNull("ParentId"), row.Bool("HasHadMembers")), Closed: row.Bool("Closed")),
            ct);
        if (rows.Count == 0)
        {
            return Outcome<LockedTeam>.Fail(StatusCodes.Status404NotFound, NotFound);
        }

        return rows[0].Closed ? Outcome<LockedTeam>.Fail(StatusCodes.Status409Conflict, Closed) : Outcome<LockedTeam>.Ok(rows[0].Team);
    }

    /// <summary>
    /// Why <paramref name="parentId"/> cannot be the parent of a team of this gender: not a present team of it (one sentence, so that the other side's teams read as unknown),
    /// or the team itself or one below it. Null when it may be. The caller holds <see cref="LockTreeAsync"/>.
    /// </summary>
    public static async Task<Refusal?> RefuseParentAsync(DbTx tx, int parentId, int gender, int? teamId, CancellationToken ct)
    {
        var present = await tx.ScalarAsync<int>($"select 1 from access.teams where id = {parentId} and gender = {gender} and closed_at is null", ct);
        if (present is null)
        {
            return new Refusal(StatusCodes.Status422UnprocessableEntity, BadParent);
        }

        if (teamId is not int id)
        {
            return null;
        }

        // Up from the proposed parent through present teams; "union" ends it even on a loop.
        var below = await tx.ScalarAsync<int>(
            $"""
            with recursive up as (
              select t.id, t.parent_id from access.teams t where t.id = {parentId} and t.closed_at is null
              union
              select t.id, t.parent_id from access.teams t join up on t.id = up.parent_id where t.closed_at is null)
            select 1 from up where id = {id}
            """,
            ct);
        return below is null ? null : new Refusal(StatusCodes.Status422UnprocessableEntity, BelowItself);
    }

    /// <summary>One row of the record and its event, on the caller's transaction: one per changed fact.</summary>
    public static async Task RecordAsync(DbTx tx, TimeProvider clock, ChangedFact change, string? oldValue, string? newValue, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"""
            insert into access.team_changes (team_id, token, change, old_value, new_value, changed_by, changed_at)
            values ({change.TeamId}, {change.Token}, {change.Change}, {oldValue}, {newValue}, {change.By}, {clock.GetUtcNow()})
            """,
            ct);
        await Outbox.WriteAsync(tx, "access.team_changed", new TeamChanged(change.TeamId, change.Change, change.By), AccessJson.Default.TeamChanged, clock, ct);
    }

    /// <summary>The present teams of these genders, by gender, name and id, or only <paramref name="teamId"/> of them.</summary>
    public static async Task<IReadOnlyList<TeamView>> ViewsAsync(DbTx tx, int[] genders, int? teamId, CancellationToken ct)
    {
        var teams = await tx.ListAsync(
            $"""
            select t.id as "Id", t.name as "Name", t.gender as "Gender", p.id as "ParentId", p.name as "ParentName",
                   exists(select 1 from access.team_members m where m.team_id = t.id) as "HasHadMembers"
            from access.teams t
            left join access.teams p on p.id = t.parent_id and p.closed_at is null
            where t.closed_at is null and t.gender = any({genders}) and coalesce({teamId}, t.id) = t.id
            order by t.gender, t.name, t.id
            limit {MaxTeams}
            """,
            row =>
            {
                var parentId = row.IntOrNull("ParentId");
                var parentName = row.TextOrNull("ParentName");
                var parent = parentId is int id ? new TeamParent(id, parentName!) : null;
                return new TeamView(row.Int("Id"), row.Text("Name"), row.Int("Gender"), parent, row.Bool("HasHadMembers"), []);
            },
            ct);
        var members = await MembersAsync(tx, teams.Select(t => t.Id).ToArray(), ct);
        return [.. teams.Select(t => t with { Members = [.. members[t.Id]] })];
    }

    /// <summary>The live members of these teams: coordinators, data administrators, members, each by name, then number.</summary>
    public static async Task<ILookup<int, TeamMemberView>> MembersAsync(DbTx tx, int[] teamIds, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select m.team_id as "TeamId", m.token as "Token", coalesce(p.name, '')::text as "Name", m.position::text as "Position"
            from access.team_members m
            left join lateral (select v.name from membership.v_members v where v.token = m.token order by v.user_id limit 1) p on true
            where m.team_id = any({teamIds}) and m.ended_at is null
            order by case m.position when 'coordinator' then 1 when 'data_administrator' then 2 else 3 end, lower(coalesce(p.name, '')::text), m.token
            limit {MaxMemberships}
            """,
            row => (TeamId: row.Int("TeamId"), Member: new TeamMemberView(row.Int("Token"), PhpText.HtmlDecode(row.Text("Name")), row.Text("Position"))),
            ct);
        return rows.ToLookup(r => r.TeamId, r => r.Member);
    }

    /// <summary>Commits the write and answers the team as the list shows it, read inside the same transaction.</summary>
    public static async Task<IResult> CommitAsync(DbTx tx, int teamId, int[] genders, CancellationToken ct)
    {
        var view = (await ViewsAsync(tx, genders, teamId, ct))[0];
        await tx.CommitAsync(ct);
        return Results.Json(new TeamAnswer(view), AccessJson.Answers.TeamAnswer);
    }
}

/// <summary>One changed fact: which team, what changed, about which member (null for the team itself), by which user.</summary>
internal sealed record ChangedFact(int TeamId, string Change, int? Token, int By);

/// <summary>The event access.team_changed. It names no member: an account deletion erases the change rows, and the outbox keeps its events.</summary>
internal sealed record TeamChanged(int TeamId, string Change, int By);
