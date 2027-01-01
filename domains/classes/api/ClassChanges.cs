using System.Text.Json;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// The published command for classes through an AI app, for super admins only. It runs the checks and writes of the routes that open, correct and close a class (<see cref="ClassWrites"/>)
/// on the caller's transaction and says what came of them. Nothing is committed here: the caller commits to make the changes and rolls back to preview them. The caller asks <see cref="MayAsync"/>
/// before it opens the transaction.
/// </summary>
public static class ClassChanges
{
    public const int Most = 50;

    public const string JustCreated = "This class was just created";

    private const string NotAllowed = "You do not have permission to do that";

    /// <summary>The actions there are.</summary>
    public static IReadOnlyList<string> Actions => ClassChangeAsks.Actions;

    public static Task<bool> MayAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return permissions.IsSuperAdminAsync(caller, ct);
    }

    /// <summary>All of them or none: at the first refusal the caller must roll back. <paramref name="changes"/> is a JSON list of the values of each.</summary>
    public static async Task<ChangeResult> PreviewOrMakeAsync(DbTx tx, TimeProvider clock, Caller caller, string action, JsonElement changes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(caller);
        if (changes.ValueKind != JsonValueKind.Array || changes.GetArrayLength() is 0 or > Most)
        {
            return Refused($"Give 1 to {Most} changes", 0);
        }

        var asks = new List<ClassChangeAsk>(changes.GetArrayLength());
        foreach (var values in changes.EnumerateArray())
        {
            var ask = ClassChangeAsks.Read(action, values);
            if (!ask.IsSuccess)
            {
                return Refused(ask.Error!, asks.Count + 1);
            }

            asks.Add(ask.Value!);
        }

        await LockAsync(tx, asks, ct);
        if (!await Permissions.IsStillSuperAdminAsync(tx, caller, ct))
        {
            return Refused(NotAllowed, 0);
        }

        var steps = new ClassChangeSteps(tx, clock, caller.Token, ct);
        var lines = new List<ChangeLine>(asks.Count);
        foreach (var ask in asks)
        {
            var line = await steps.ApplyAsync(ask);
            if (!line.IsSuccess)
            {
                return Refused(line.Error!, lines.Count + 1);
            }

            lines.Add(line.Value!);
        }

        return new ChangeResult(lines, null, 0);
    }

    /// <summary>
    /// The screen's one class a minute of the same side, level, location, city and country, shared with its route. Asked when classes are about to be committed, after
    /// <see cref="PreviewOrMakeAsync"/> made them on the same transaction; any other change takes no turn. The turns of all the openings are taken, or none. Null when they were; else why not.
    /// </summary>
    public static async Task<string?> TakeTurnsAsync(DbTx tx, MemberRateLimit limit, string action, JsonElement changes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(limit);
        if (action != ClassChangeAsks.Open)
        {
            return null;
        }

        var steps = new ClassChangeSteps(tx, TimeProvider.System, 0, ct);
        var signatures = new List<int>();
        foreach (var values in changes.EnumerateArray())
        {
            var input = await steps.NewClassAsync(ClassChangeAsks.Read(action, values).Value!);
            if (!input.IsSuccess)
            {
                return input.Error;
            }

            signatures.Add(ClassWrites.Signature(input.Value!));
        }

        return limit.AllowEach("class_create", signatures, 1, 60) ? null : JustCreated;
    }

    // The classes' rows, by id, before any write.
    private static async Task LockAsync(DbTx tx, IReadOnlyList<ClassChangeAsk> asks, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        int[] ids = [.. asks.Select(a => a.ClassId).OfType<int>()];
        await tx.ListAsync($"""select id as "Id" from classes.classes where id = any({ids}) order by id for update""", row => row.Int("Id"), ct);
    }

    private static ChangeResult Refused(string detail, int failed) => new([], detail, failed);
}
