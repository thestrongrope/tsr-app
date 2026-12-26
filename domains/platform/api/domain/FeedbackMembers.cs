using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

internal sealed record FeedbackMember(int UserId, int Token, string Name);

/// <summary>Why nothing can be recorded for a member number, as the answer says it.</summary>
internal sealed record FeedbackRefusal(int Status, string Detail);

/// <summary>
/// The members a request can be recorded for (issue 460): those with an account, because nobody else would see it. An account is a number above 0, a sign-in (linked or used) and no completed deletion;
/// when two users share a number it is the lower user id, the rule of the other single-member lookups. An extra student has a number and no account.
/// </summary>
internal static partial class FeedbackMembers
{
    public const string SearchBucket = "feedback_members";

    public const int MaxResults = 20;

    private const int MinNameLength = 2;

    private const long NoToken = -1;

    /// <summary>By part of the name (two characters or more) or by the whole member number; ordered by name, then number.</summary>
    public static async Task<IReadOnlyList<FeedbackMember>> SearchAsync(DbTx tx, string term, CancellationToken ct)
    {
        var wanted = PhpText.Trim(term);
        var like = PhpText.CodePointCount(wanted) < MinNameLength ? null : LikePattern(wanted);
        var token = TokenOf(wanted);
        return like is null && token == NoToken ? [] : await AccountsAsync(tx, like, token, ct);
    }

    public static async Task<FeedbackMember?> ByTokenAsync(DbTx tx, long token, CancellationToken ct) =>
        (await AccountsAsync(tx, null, token, ct)).SingleOrDefault();

    /// <summary>Why <see cref="ByTokenAsync"/> found nobody.</summary>
    public static async Task<FeedbackRefusal> RefusalAsync(DbTx tx, long token, CancellationToken ct)
    {
        var (known, deleted) = (await tx.ListAsync(
            $"""
            select exists (select 1 from identity.v_users u where u.token = {token}) as known,
                   exists (select 1 from identity.v_completed_deletions d where d.token = {token}) as deleted
            """,
            row => (row.Bool("known"), row.Bool("deleted")),
            ct)).Single();
        if (!known)
        {
            return new FeedbackRefusal(StatusCodes.Status404NotFound, "There is no member with this number.");
        }

        return new FeedbackRefusal(StatusCodes.Status409Conflict, deleted ? "This member has no account any more." : "This member has no account in the app.");
    }

    // The one user of each number is chosen before the name is compared, so a second user's name never finds the first.
    private static Task<List<FeedbackMember>> AccountsAsync(DbTx tx, string? like, long token, CancellationToken ct) =>
        tx.ListAsync(
            $"""
            with accounts as (
              select distinct on (u.token) u.token, u.id as user_id
              from identity.v_users u
              where u.token > 0 and (u.has_firebase_link or u.has_signed_in)
                and not exists (select 1 from identity.v_completed_deletions d where d.token = u.token)
              order by u.token, u.id)
            select a.user_id, a.token, coalesce(m.name::text, '') as name
            from accounts a
            left join membership.v_members m on m.user_id = a.user_id
            where a.token = {token} or lower(m.name::text) like {like} escape '!'
            order by rtrim(coalesce(m.name::text, '')) collate "geo_ci_ai", a.token
            limit {MaxResults}
            """,
            row => new FeedbackMember(row.Int("user_id"), row.Int("token"), PhpText.HtmlDecode(row.Text("name"))),
            ct);

    // Lower case, with ! as the escape, so a typed % or _ matches itself.
    private static string LikePattern(string term) =>
        "%" + term.ToLowerInvariant().Replace("!", "!!", StringComparison.Ordinal).Replace("%", "!%", StringComparison.Ordinal).Replace("_", "!_", StringComparison.Ordinal) + "%";

    private static long TokenOf(string term) =>
        Digits().IsMatch(term) && long.TryParse(term, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : NoToken;

    [GeneratedRegex("^[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Digits();
}
