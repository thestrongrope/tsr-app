using System.Text.Json;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api;

/// <summary>One change asked for: an action of <see cref="TeamChanges.Actions"/> and its values, a JSON object.</summary>
public sealed record TeamChangeAsk(string Action, JsonElement Values);

/// <summary>One thing that changes, in words, with the old and new values and the members it names.</summary>
public sealed record TeamChangeLine(string Text, string? Old, string? New, IReadOnlyList<int> Members);

/// <summary>What came of the changes, or why one was refused: <paramref name="Failed"/> is its number, from 1, and 0 when none in particular.</summary>
public sealed record TeamChangeResult(IReadOnlyList<TeamChangeLine> Lines, string? Refusal, int Failed);

/// <summary>
/// The published command for changing teams and groups through an AI app, for super admins only. It runs the checks and writes of the /admin/teams and /admin/team-groups routes
/// (<see cref="TeamWrites"/>, <see cref="GroupWrites"/>) on the caller's transaction and says what came of them. Nothing is committed here: the caller commits to make the changes and rolls back to preview them.
/// </summary>
public static class TeamChanges
{
    public const int Most = 50;

    private const string NotAllowed = "You do not have permission to do that";

    /// <summary>The actions there are.</summary>
    public static IReadOnlyList<string> Actions => TeamSteps.Actions;

    /// <summary>All of them or none: at the first refusal the caller must roll back.</summary>
    public static async Task<TeamChangeResult> PreviewOrMakeAsync(DbTx tx, TimeProvider clock, Caller caller, IReadOnlyList<TeamChangeAsk> changes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(changes);
        if (await ActorAsync(tx, caller, ct) is not { } actor)
        {
            return Refused(NotAllowed, 0);
        }

        if (changes.Count is 0 or > Most)
        {
            return Refused($"Give 1 to {Most} changes", 0);
        }

        var steps = new List<TeamStep>(changes.Count);
        foreach (var change in changes)
        {
            var (step, invalid) = TeamSteps.Read(change);
            if (invalid is not null)
            {
                return Refused(invalid.Detail, steps.Count + 1);
            }

            steps.Add(step!);
        }

        var scope = await TeamSnapshot.LockAsync(tx, steps, ct);
        var before = await TeamSnapshot.ReadAsync(tx, clock, actor.Genders, scope, steps, ct);
        var lines = new List<TeamChangeLine>();
        var opened = new OpenedHere([], []);
        for (var i = 0; i < steps.Count; i++)
        {
            var (refused, team, group) = await steps[i].Apply(tx, clock, actor, ct);
            if (refused is not null)
            {
                return Refused(refused.Detail, i + 1);
            }

            var after = await before.AfterAsync(tx, clock, actor.Genders, steps[i], team, group, ct);
            lines.AddRange(TeamLines.Between(before, after, opened));
            before = after;
        }

        return new TeamChangeResult(lines, null, 0);
    }

    /// <summary>
    /// The present teams and groups, narrowed to part of a name, a gender and a member (in the team or the group), as GET /admin/teams answers them; null when the caller may not.
    /// </summary>
    public static async Task<(string Json, int Rows)?> ListAsync(DbTx tx, Caller caller, string? name, int? gender, int? member, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(caller);
        if (await ActorAsync(tx, caller, ct) is not { } actor)
        {
            return null;
        }

        int[] genders = gender is int one ? [one] : actor.Genders;
        var teams = (await TeamStore.ViewsAsync(tx, genders, null, ct))
            .Where(t => Named(t.Name, name) && (member is null || t.Members.Any(m => m.Token == member || m.StandIn?.Token == member)))
            .ToList();
        var groups = (await GroupStore.ViewsAsync(tx, genders, null, member, ct)).Where(g => Named(g.Name, name)).ToList();
        return (JsonSerializer.Serialize(new TeamsAnswer(genders, teams, groups), AccessJson.Answers.TeamsAnswer), teams.Count + groups.Count);
    }

    private static bool Named(string name, string? part) => part is null || name.Contains(part, StringComparison.OrdinalIgnoreCase);

    // Read on the caller's transaction, so that no second connection is held. A super admin reaches both sides.
    private static async Task<TeamActor?> ActorAsync(DbTx tx, Caller caller, CancellationToken ct)
    {
        var role = await tx.ScalarAsync<int>($"select roleid from access.user_roles where user_id = {caller.UserId} limit 1", ct);
        return caller.Token != 0 && role == ClassAccessRules.RoleSuperAdmin
            ? new TeamActor(caller.UserId, [AccessEngine.GenderGents, AccessEngine.GenderLadies])
            : null;
    }

    private static TeamChangeResult Refused(string detail, int failed) => new([], detail, failed);
}
