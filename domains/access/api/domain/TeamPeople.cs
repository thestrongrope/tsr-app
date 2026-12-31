using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>
/// The people HR finds for a team: any member, of either gender, but the guest number and a member whose account deletion is completed. Reads the published views of
/// membership, classes and identity. No phone, email address or class name is selected.
/// </summary>
internal static class TeamPeople
{
    public const string NotFound = "Member not found";

    /// <summary>Is there such a member? The add takes the member's lock first, so that a deletion cannot complete between this and the insert.</summary>
    public static async Task<bool> ExistsAsync(DbTx tx, int token, CancellationToken ct) =>
        await tx.ScalarAsync<int>(
            $"""
            select 1 from membership.v_members m
            where m.token = {token} and m.token > 0 and not exists (select 1 from identity.v_completed_deletions d where d.token = m.token)
            limit 1
            """,
            ct) is not null;

    /// <summary>Up to 20 members by name or member number, from two characters.</summary>
    public static async Task<IReadOnlyList<Person>> SearchAsync(DbTx tx, string term, int[] genders, CancellationToken ct)
    {
        var q = PhpText.Trim(term);
        if (PhpText.CodePointCount(q) < 2)
        {
            return [];
        }

        var like = AdminMembers.LikePattern(q);
        var number = AdminMembers.TokenOfTerm(q);
        var tokens = await tx.ListAsync(
            $"""
            select f.token as "Token" from (
              select distinct on (m.token) m.token, coalesce(m.name, '')::text as name
              from membership.v_members m
              where m.token > 0 and (lower(m.name) like {like} escape '!' or m.token = {number})
                and not exists (select 1 from identity.v_completed_deletions d where d.token = m.token)
              order by m.token, m.user_id) f
            order by lower(f.name), f.token
            limit {AdminMembers.MaxResults}
            """,
            row => row.Int("Token"),
            ct);
        return await LoadAsync(tx, [.. tokens], genders, ct);
    }

    /// <summary>One person, or null when there is none to show.</summary>
    public static async Task<Person?> FindAsync(DbTx tx, int token, int[] genders, CancellationToken ct) =>
        await ExistsAsync(tx, token, ct) ? (await LoadAsync(tx, [token], genders, ct))[0] : null;

    private static async Task<IReadOnlyList<Person>> LoadAsync(DbTx tx, int[] tokens, int[] genders, CancellationToken ct)
    {
        var teams = await TeamsOfAsync(tx, tokens, genders, ct);
        return await tx.ListAsync(
            $"""
            select p.token as "Token", p.name as "Name", p.city as "City",
              array(select distinct c.code::text from classes.v_enrolments e join classes.v_classes c on c.id = e.class_id
                    where e.token_no = p.token and e.status = 'A' and e.removed_at is null and c.status = 'A' order by 1) as "Attends",
              array(select c.code::text from classes.v_classes c where c.teacher = p.token and c.status = 'A' order by 1) as "Teaches"
            from (
              select distinct on (m.token) m.token, coalesce(m.name, '')::text as name, nullif(m.city::text, '') as city
              from membership.v_members m
              where m.token = any({tokens})
              order by m.token, m.user_id) p
            order by lower(p.name), p.token
            """,
            row =>
            {
                var token = row.Int("Token");
                var city = row.TextOrNull("City");
                return new Person(
                    token,
                    PhpText.HtmlDecode(row.Text("Name")),
                    city is null ? null : PhpText.HtmlDecode(city),
                    row.TextArray("Attends"),
                    row.TextArray("Teaches"),
                    [.. teams[token]]);
            },
            ct);
    }

    // Present teams on the caller's sides only.
    private static async Task<ILookup<int, PersonTeam>> TeamsOfAsync(DbTx tx, int[] tokens, int[] genders, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"""
            select m.token as "Token", t.id as "TeamId", t.name as "TeamName", t.gender as "Gender", m.position::text as "Position"
            from access.team_members m
            join access.teams t on t.id = m.team_id
            where m.token = any({tokens}) and m.ended_at is null and t.closed_at is null and t.gender = any({genders})
            order by t.gender, t.name, t.id
            """,
            row => (Token: row.Int("Token"), Team: new PersonTeam(row.Int("TeamId"), row.Text("TeamName"), row.Int("Gender"), row.Text("Position"))),
            ct);
        return rows.ToLookup(r => r.Token, r => r.Team);
    }
}
