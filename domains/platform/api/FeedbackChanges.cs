using System.Globalization;
using System.Text.Json;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>
/// The published command for feedback through an AI app. It runs the checks and writes of the feedback screen's routes (<see cref="FeedbackWrites"/>) on the caller's transaction and says what came of them.
/// Nothing is committed here: the caller commits to make the changes and rolls back to preview them. The caller asks <see cref="MayAsync"/> before it opens the transaction.
/// </summary>
public static class FeedbackChanges
{
    public const int Most = 50;

    public const int PageSize = 50;

    public const string Throttled = FeedbackReview.Throttled;

    /// <summary>The actions there are.</summary>
    public static IReadOnlyList<string> Actions => FeedbackSteps.Actions;

    public static Task<bool> MayAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return permissions.CanAsync(caller, "feedback:review", AccessTarget.None, ct);
    }

    /// <summary>The screen's 120 marks an hour, shared with its routes: each change is one, and they are taken together or not at all.</summary>
    public static bool TakeTurns(MemberRateLimit limit, int userId, int count)
    {
        ArgumentNullException.ThrowIfNull(limit);
        return limit.Allow(FeedbackReview.MarkBucket, userId, FeedbackReview.CallsPerHour, FeedbackReview.WindowSeconds, count);
    }

    /// <summary>All of them or none: at the first refusal the caller must roll back. <paramref name="changes"/> is a JSON list of the values of each.</summary>
    public static async Task<ChangeResult> PreviewOrMakeAsync(
        DbTx tx, TimeProvider clock, IFeedbackNotice notices, Caller caller, string action, JsonElement changes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(notices);
        ArgumentNullException.ThrowIfNull(caller);
        if (changes.ValueKind != JsonValueKind.Array || changes.GetArrayLength() is 0 or > Most)
        {
            return Refused($"Give 1 to {Most} changes", 0);
        }

        var steps = new List<FeedbackStep>(changes.GetArrayLength());
        foreach (var values in changes.EnumerateArray())
        {
            var step = FeedbackSteps.Read(action, values);
            if (!step.IsSuccess)
            {
                return Refused(step.Error!, steps.Count + 1);
            }

            steps.Add(step.Value!);
        }

        await LockAsync(tx, steps, ct);
        var lines = new List<ChangeLine>(steps.Count);
        var messages = 0;
        foreach (var step in steps)
        {
            var (line, sent, refusal) = await ApplyAsync(tx, clock, notices, caller.UserId, step, ct);
            if (refusal is not null)
            {
                return Refused(refusal, lines.Count + 1);
            }

            lines.Add(line!);
            messages += sent ? 1 : 0;
        }

        return new ChangeResult(lines, null, 0, messages);
    }

    /// <summary>One page of the items, in the screen's order, as JSON: narrowed to open or closed ones (null: all) and to one sender's member number.</summary>
    public static async Task<(string Json, int Rows)> ListAsync(NpgsqlDataSource source, bool? closed, int? member, int offset, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        var items = await FeedbackReview.PageAsync(source, offset, PageSize, ct, closed, member);
        var total = await FeedbackReview.CountAsync(source, closed, member, ct);
        int? next = (long)offset + items.Count < total ? offset + items.Count : null;
        var answer = new FoundFeedbackPage([.. items.Select(FoundFeedback.Of)], total, next);
        return (JsonSerializer.Serialize(answer, PlatformJson.Answers.FoundFeedbackPage), items.Count);
    }

    // Every lock of the changes before any write: the items' rows by id, or the members' feedback locks by user id.
    private static async Task LockAsync(DbTx tx, IReadOnlyList<FeedbackStep> steps, CancellationToken ct)
    {
        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        int[] ids = [.. steps.Where(s => s.Recording is null && s.Id <= int.MaxValue).Select(s => (int)s.Id)];
        await tx.ListAsync($"""select id as "Id" from platform.feedback where id = any({ids}) order by id for update""", row => row.Int("Id"), ct);

        var users = new SortedSet<int>();
        foreach (var token in steps.Select(s => s.Recording?.MemberToken).OfType<long>().Distinct())
        {
            if (await FeedbackMembers.ByTokenAsync(tx, token, ct) is { } member)
            {
                users.Add(member.UserId);
            }
        }

        foreach (var user in users)
        {
            await FeedbackLock.TakeAsync(tx, user, ct);
        }
    }

    // One change: its line and whether it sends a message, or why it is refused. A change that would change nothing is refused, which the routes answer quietly.
    private static Task<(ChangeLine? Line, bool Sent, string? Refusal)> ApplyAsync(
        DbTx tx, TimeProvider clock, IFeedbackNotice notices, int reviewer, FeedbackStep step, CancellationToken ct) => step.Action switch
        {
            FeedbackSteps.Record => RecordAsync(tx, clock, notices, reviewer, step, ct),
            FeedbackSteps.Start or FeedbackSteps.Unstart => StartAsync(tx, clock, step, ct),
            _ => MarkAsync(tx, clock, notices, reviewer, step, ct),
        };

    private static async Task<(ChangeLine?, bool, string?)> RecordAsync(
        DbTx tx, TimeProvider clock, IFeedbackNotice notices, int reviewer, FeedbackStep step, CancellationToken ct)
    {
        var recorded = await FeedbackWrites.RecordAsync(tx, notices, clock, reviewer, step.Recording!, ct);
        return recorded.Refusal is { } refusal ? (null, false, refusal.Detail) : (FeedbackLines.Recorded(recorded), true, null);
    }

    private static async Task<(ChangeLine?, bool, string?)> StartAsync(DbTx tx, TimeProvider clock, FeedbackStep step, CancellationToken ct)
    {
        var start = step.Action == FeedbackSteps.Start;
        var before = (await FeedbackReview.ItemAsync(tx, step.Id, ct))?.State;
        var started = await FeedbackWrites.StartAsync(tx, step.Id, start ? clock.GetUtcNow() : null, ct);
        if (started.Item is null)
        {
            return (null, false, FeedbackReview.NotFound);
        }

        if (started.WasClosed)
        {
            return (null, false, FeedbackReview.StartClosed);
        }

        return started.Changed
            ? (FeedbackLines.Started(step, before!, started.Item), false, null)
            : (null, false, Already(step.Id, start ? "in progress" : "in Received"));
    }

    private static async Task<(ChangeLine?, bool, string?)> MarkAsync(
        DbTx tx, TimeProvider clock, IFeedbackNotice notices, int reviewer, FeedbackStep step, CancellationToken ct)
    {
        var before = (await FeedbackReview.ItemAsync(tx, step.Id, ct))?.State;
        var marked = await FeedbackWrites.MarkAsync(tx, notices, clock, step.Id, reviewer, step.Ask, ct);
        if (marked.Item is null)
        {
            return (null, false, FeedbackReview.NotFound);
        }

        return marked.Changed
            ? (FeedbackLines.Marked(step, before!, marked), marked.Notice is not null, null)
            : (null, false, Already(step.Id, step.Action == FeedbackSteps.Close ? "closed" : "open"));
    }

    private static string Already(long id, string state) => string.Create(CultureInfo.InvariantCulture, $"Feedback {id} is already {state}");

    private static ChangeResult Refused(string detail, int failed) => new([], detail, failed);
}
