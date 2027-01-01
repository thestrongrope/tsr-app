using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>A team as a write sees it, its row locked.</summary>
internal sealed record LockedTeam(int Id, string Name, int Gender, bool HasHadMembers, string? Rhythm);

/// <summary>Reading and locking teams, and the record of a change. Member names come from membership's published view.</summary>
internal static class TeamStore
{
    public const string NotInTeam = "They are not in this team";
    public const string NotFound = "Team not found";
    private const string Closed = "This team is closed";
    private const int MaxTeams = 1000;
    private const int MaxMemberships = 10000;

    /// <summary>Locks the team's row, then 404 when it is unknown or outside the reach (the same answer), then 409 when it is closed.</summary>
    public static async Task<Outcome<LockedTeam>> OpenAsync(DbTx tx, int teamId, int[] genders, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        var rows = await tx.ListAsync(
            $"""
            select t.id as "Id", t.name as "Name", t.gender as "Gender",
                   exists(select 1 from access.team_members m where m.team_id = t.id) as "HasHadMembers",
                   t.closed_at is not null as "Closed", t.rhythm::text as "Rhythm"
            from access.teams t
            where t.id = {teamId} and t.gender = any({genders})
            for update of t
            """,
            row => (Team: new LockedTeam(row.Int("Id"), row.Text("Name"), row.Int("Gender"), row.Bool("HasHadMembers"), row.TextOrNull("Rhythm")), Closed: row.Bool("Closed")),
            ct);
        if (rows.Count == 0)
        {
            return Outcome<LockedTeam>.Fail(StatusCodes.Status404NotFound, NotFound);
        }

        return rows[0].Closed ? Outcome<LockedTeam>.Fail(StatusCodes.Status409Conflict, Closed) : Outcome<LockedTeam>.Ok(rows[0].Team);
    }

    /// <summary>One row of the record and its event, on the caller's transaction: one per changed fact.</summary>
    public static async Task RecordAsync(DbTx tx, TimeProvider clock, ChangedFact change, string? oldValue, string? newValue, CancellationToken ct)
    {
        await tx.ExecuteAsync(
            $"""
            insert into access.team_changes (team_id, token, for_token, change, old_value, new_value, changed_by, changed_at)
            values ({change.TeamId}, {change.Token}, {change.ForToken}, {change.Change}, {oldValue}, {newValue}, {change.By}, {clock.GetUtcNow()})
            """,
            ct);
        await Outbox.WriteAsync(tx, "access.team_changed", new TeamChanged(change.TeamId, change.Change, change.Change.StartsWith("stand_in_", StringComparison.Ordinal) ? null : change.By), AccessJson.Default.TeamChanged, clock, ct);
    }

    /// <summary>The present teams of these genders, by gender, name and id, or only <paramref name="teamId"/> of them.</summary>
    public static async Task<IReadOnlyList<TeamView>> ViewsAsync(DbTx tx, int[] genders, int? teamId, CancellationToken ct)
    {
        var teams = await tx.ListAsync(
            $"""
            select t.id as "Id", t.name as "Name", t.gender as "Gender",
                   exists(select 1 from access.team_members m where m.team_id = t.id) as "HasHadMembers", t.rhythm::text as "Rhythm"
            from access.teams t
            where t.closed_at is null and t.gender = any({genders}) and coalesce({teamId}, t.id) = t.id
            order by t.gender, t.name, t.id
            limit {MaxTeams}
            """,
            row => new TeamView(row.Int("Id"), row.Text("Name"), row.Int("Gender"), row.Bool("HasHadMembers"), [], row.TextOrNull("Rhythm")),
            ct);
        var members = await MembersAsync(tx, teams.Select(t => t.Id).ToArray(), ct);
        return [.. teams.Select(t => t with { Members = [.. members[t.Id].Select(m => new TeamMemberView(m.Token, m.Name, m.Position, m.StandIn))] })];
    }

    /// <summary>The live members of these teams, each with their stand-in: coordinators, data administrators, members, each by name, then number.</summary>
    public static async Task<ILookup<int, TeamMemberRow>> MembersAsync(DbTx tx, int[] teamIds, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select m.team_id as "TeamId", m.id as "Id", m.token as "Token", coalesce(p.name, '')::text as "Name", m.position::text as "Position",
                   s.token as "StandIn", coalesce(n.name, '')::text as "StandInName"
            from access.team_members m
            left join lateral (select v.name from membership.v_members v where v.token = m.token order by v.user_id limit 1) p on true
            left join access.team_stand_ins s on s.team_id = m.team_id and s.coordinator_token = m.token and s.ended_at is null
            left join lateral (select v.name from membership.v_members v where v.token = s.token order by v.user_id limit 1) n on true
            where m.team_id = any({teamIds}) and m.ended_at is null
            order by case m.position when 'coordinator' then 1 when 'data_administrator' then 2 else 3 end, lower(coalesce(p.name, '')::text), m.token
            limit {MaxMemberships}
            """,
            row =>
            {
                var standInName = PhpText.HtmlDecode(row.Text("StandInName"));
                var standIn = row.IntOrNull("StandIn") is int token ? new StandInPerson(token, standInName) : null;
                return (TeamId: row.Int("TeamId"), Member: new TeamMemberRow(row.Int("Id"), row.Int("Token"), PhpText.HtmlDecode(row.Text("Name")), row.Text("Position"), standIn));
            },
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

/// <summary>A live membership as read: its row id, the member, and their stand-in.</summary>
internal sealed record TeamMemberRow(int Id, int Token, string Name, string Position, StandInPerson? StandIn);

/// <summary>One changed fact: which team, what changed, about which member (null for the team itself), by which user; for a stand-in, the coordinator they stand in for.</summary>
internal sealed record ChangedFact(int TeamId, string Change, int? Token, int By, int? ForToken = null);

/// <summary>The event access.team_changed. It names no member: an account deletion erases the change rows, and the outbox keeps its events.</summary>
internal sealed record TeamChanged(int TeamId, string Change, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? By);
