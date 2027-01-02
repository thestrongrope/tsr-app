using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Domain;

/// <summary>Who is on the MCQ page: an editor may do everything, a reviewer only what is assigned to them.</summary>
internal sealed record McqRights(Caller Caller, bool Editor);

/// <summary>Someone who holds the permission to review MCQs.</summary>
internal sealed record McqReviewer(int Token, string Name);

/// <summary>
/// Who may use the MCQ page: a member who holds <c>standard-mcqs:update</c> (an editor), and for the MCQ and language assigned to them a
/// member who holds <c>standard-mcqs:review</c> (a reviewer). Both are asked at each request. What is not a reviewer's is 404, so an answer
/// does not tell what exists. One deliberate exception: with an MCQ assigned to them, <see cref="McqDrafts"/> gives a reviewer's AI app up to 2
/// translations in use of the same subject, for the wording, whoever they are assigned to.
/// </summary>
internal static class McqAccess
{
    private const string Update = "standard-mcqs:update";
    private const string Review = "standard-mcqs:review";

    /// <summary>For an editor's route: the caller, else 401, 404 for a reviewer, or 403.</summary>
    public static async Task<(Caller? Caller, IResult? Refusal)> GuardAsync(HttpContext context, Permissions permissions, CancellationToken ct)
    {
        var (rights, refusal) = await ReviewGuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return (null, refusal);
        }

        return rights!.Editor ? (rights.Caller, null) : (null, McqStore.NotFound());
    }

    /// <summary>For a route a reviewer may use too: what the caller is, else 401 or 403. A reviewer is still to be checked with <see cref="MayAsync"/>.</summary>
    public static async Task<(McqRights? Rights, IResult? Refusal)> ReviewGuardAsync(HttpContext context, Permissions permissions, CancellationToken ct)
    {
        var caller = context.GetCaller();
        if (caller is null)
        {
            return (null, Problem.Unauthenticated());
        }

        var rights = await RightsAsync(permissions, caller, ct);
        return rights is null ? (null, Refusals.NotPermitted()) : (rights, null);
    }

    /// <summary>What the member is on the MCQ page now; null when neither an editor nor a reviewer.</summary>
    public static async Task<McqRights?> RightsAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        if (await permissions.CanAsync(caller, Update, AccessTarget.None, ct))
        {
            return new McqRights(caller, true);
        }

        return await IsReviewerAsync(permissions, caller, ct) ? new McqRights(caller, false) : null;
    }

    public static Task<bool> IsReviewerAsync(Permissions permissions, Caller caller, CancellationToken ct) =>
        permissions.CanAsync(caller, Review, AccessTarget.None, ct);

    /// <summary>The languages of this lesson assigned to the member.</summary>
    public static Task<List<string>> AssignedAsync(DbTx tx, int setId, int token, CancellationToken ct) => tx.ListAsync(
        $"""select language::text as "Language" from assessment.mcq_assignments where set_id = {setId} and token = {token}""",
        row => row.Text("Language"),
        ct);

    /// <summary>May the caller read, save and put in use this lesson's text in this language?</summary>
    public static async Task<bool> MayAsync(DbTx tx, McqRights rights, int setId, string language, CancellationToken ct) =>
        rights.Editor || (await AssignedAsync(tx, setId, rights.Caller.Token, ct)).Contains(language);

    /// <summary>Everyone who holds the permission to review, by role or by name.</summary>
    public static async Task<List<McqReviewer>> ReviewersAsync(NpgsqlDataSource source, Permissions permissions, CancellationToken ct)
    {
        int[] users = [.. await permissions.HoldersAsync(Review, ct)];
        return await source.ListAsync(
            $"""
            select u.token as "Token", coalesce(nullif(m.name::text, ''), 'Member ' || u.token) as "Name"
            from identity.v_users u
            left join membership.v_members m on m.token = u.token
            where u.id = any({users}) and u.token > 0
            order by 2, 1
            """,
            row => new McqReviewer(row.Int("Token"), row.Text("Name")),
            ct);
    }
}
