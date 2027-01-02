using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>A member who can be invited, or is: their number and name.</summary>
internal sealed record InviteMember(int Token, string Name);

/// <summary>
/// The members invited to try a quiz in testing (assessment.competition_invited), and the search for members to invite (those with an account, because nobody else would see the quiz).
/// A change is made with the quiz row locked.
/// </summary>
internal static class CompetitionInvitedStore
{
    private const int MaxRows = 10_000;
    private const int MaxResults = 20;
    private const int MinNameLength = 2;
    private const long NoToken = -1;

    public static async Task<bool> IsInvitedAsync(DbTx tx, int quizId, int token, CancellationToken ct) =>
        (await tx.ScalarAsync<bool>($"select exists (select 1 from assessment.competition_invited where competition_id = {quizId} and token = {token})", ct))!.Value;

    /// <summary>The quiz's invited members, by number; a number that is no member's any more has no name.</summary>
    public static async Task<List<InviteMember>> ListAsync(DbTx tx, int quizId, CancellationToken ct)
    {
        var tokens = await tx.ListAsync(
            $"""select token as "Token" from assessment.competition_invited where competition_id = {quizId} order by token limit {MaxRows}""",
            row => row.Int("Token"),
            ct);
        var profiles = await CompetitionEntryStore.ProfilesAsync(tx, tokens, ct);
        return [.. tokens.Select(t => new InviteMember(t, profiles.TryGetValue(t, out var held) ? held.Name.UpperWords() : string.Empty))];
    }

    /// <summary>False when the member is invited already.</summary>
    public static async Task<bool> AddAsync(DbTx tx, int quizId, int token, int by, DateTimeOffset at, CancellationToken ct) =>
        await tx.ExecuteAsync(
            $"insert into assessment.competition_invited (competition_id, token, invited_at, invited_by) values ({quizId}, {token}, {at}, {by}) on conflict (competition_id, token) do nothing",
            ct) == 1;

    /// <summary>False when the member was not invited.</summary>
    public static async Task<bool> RemoveAsync(DbTx tx, int quizId, int token, CancellationToken ct) =>
        await tx.ExecuteAsync($"delete from assessment.competition_invited where competition_id = {quizId} and token = {token}", ct) == 1;

    public static Task<int> ClearAsync(DbTx tx, int quizId, CancellationToken ct) =>
        tx.ExecuteAsync($"delete from assessment.competition_invited where competition_id = {quizId}", ct);

    /// <summary>By part of the name (two characters or more) or by the whole member number; ordered by name, then number. An email or a mobile is never searched or answered.</summary>
    public static async Task<IReadOnlyList<InviteMember>> SearchAsync(DbTx tx, string term, CancellationToken ct)
    {
        var wanted = term.Trim();
        var like = wanted.Length < MinNameLength ? null : LikePattern(wanted);
        var token = long.TryParse(wanted, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : NoToken;
        // One user for each number, chosen before the name is compared: two users can share one.
        return await tx.ListAsync(
            $"""
            with accounts as (
              select distinct on (u.token) u.token, u.id as user_id
              from identity.v_users u
              where u.token > 0 and (u.has_firebase_link or u.has_signed_in)
                and not exists (select 1 from identity.v_completed_deletions d where d.token = u.token)
              order by u.token, u.id)
            select a.token as "Token", m.name::text as "Name"
            from accounts a
            join membership.v_members m on m.user_id = a.user_id
            where a.token = {token} or lower(m.name::text) like {like} escape '!'
            order by lower(m.name::text), a.token
            limit {MaxResults}
            """,
            row => new InviteMember(row.Int("Token"), (row.TextOrNull("Name") ?? string.Empty).UpperWords()),
            ct);
    }

    // Lower case, with ! as the escape, so a typed % or _ matches itself.
    private static string LikePattern(string term) =>
        "%" + term.ToLowerInvariant().Replace("!", "!!", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";
}
