using Microsoft.AspNetCore.Http;
using Tsr.Platform.Api.Features.SubmitFeedback;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

/// <summary>
/// The writes of the feedback screen on the caller's transaction: close and reopen, start and unstart, and record. The routes and the changes asked for through an AI app both run them
/// (<see cref="FeedbackChanges"/>). Nothing is committed here.
/// </summary>
internal static class FeedbackWrites
{
    /// <summary>What marking found: the item as it stands (null: no such item) and, when this call changed it, the values it replaced and the message it sent.</summary>
    public sealed record Marked(FeedbackReviewItem? Item, bool Changed, int? PreviousHandler, DateTimeOffset? PreviousHandledAt, string? TellResult, FeedbackNotice? Notice = null);

    /// <summary>What starting or unstarting found: the item as it stands (null: no such item), and whether it was closed or this call changed it.</summary>
    public sealed record Started(FeedbackReviewItem? Item, bool WasClosed, bool Changed);

    /// <summary>What recording did: the item (new, or an earlier one sent again) and the message of a new one, or why there is none.</summary>
    public sealed record Recorded(FeedbackReviewItem? Item, bool IsNew, FeedbackRefusal? Refusal, FeedbackNotice? Notice = null)
    {
        public static Recorded Refused(FeedbackRefusal refusal) => new(null, false, refusal);
    }

    public static readonly FeedbackRefusal OtherDetails =
        new(StatusCodes.Status409Conflict, "This request was already recorded with other details. Look for it in the list before you record it again.");

    /// <param name="ask">What the reviewer asked for; null marks the item unhandled.</param>
    public static async Task<Marked> MarkAsync(DbTx tx, IFeedbackNotice notices, TimeProvider clock, long id, int reviewer, FeedbackAsk? ask, CancellationToken ct)
    {
        var locked = await tx.ListAsync(
            $"select handled_at, handled_by from platform.feedback where id = {id} for update",
            row => (At: row.InstantOrNull("handled_at"), By: row.IntOrNull("handled_by")),
            ct);
        if (locked.Count == 0)
        {
            return new Marked(null, false, null, null, null);
        }

        var (previousAt, previousBy) = locked[0];
        var changed = (previousAt is not null) != (ask is not null);
        var (tellResult, notice) = ask is null ? (null, null) : await TellAsync(tx, notices, clock, id, ask, changed, ct);
        if (changed)
        {
            await WriteAsync(tx, clock, id, reviewer, ask, ct);
        }

        return new Marked(await FeedbackReview.ItemAsync(tx, id, ct), changed, previousBy, previousAt, tellResult, notice);
    }

    /// <param name="startedAt">The time work started; null puts the item back to received.</param>
    public static async Task<Started> StartAsync(DbTx tx, long id, DateTimeOffset? startedAt, CancellationToken ct)
    {
        var locked = await tx.ListAsync(
            $"select handled_at, started_at from platform.feedback where id = {id} for update",
            row => (Closed: row.InstantOrNull("handled_at") is not null, Started: row.InstantOrNull("started_at") is not null),
            ct);
        if (locked.Count == 0)
        {
            return new Started(null, false, false);
        }

        var (closed, started) = locked[0];
        var changed = !closed && started != (startedAt is not null);
        if (changed)
        {
            await tx.ExecuteAsync($"update platform.feedback set started_at = {startedAt} where id = {id}", ct);
        }

        return new Started(await FeedbackReview.ItemAsync(tx, id, ct), closed, changed);
    }

    /// <summary>The member, the lock on their feedback, then the row, its event and the message to them.</summary>
    public static async Task<Recorded> RecordAsync(DbTx tx, IFeedbackNotice notices, TimeProvider clock, int reviewer, FeedbackRecording recording, CancellationToken ct)
    {
        var asked = await FeedbackMembers.ByTokenAsync(tx, recording.MemberToken, ct);
        if (asked is null)
        {
            return Recorded.Refused(await FeedbackMembers.RefusalAsync(tx, recording.MemberToken, ct));
        }

        await tx.ExecuteAsync($"set local lock_timeout = '5s'", ct);
        await FeedbackLock.TakeAsync(tx, asked.UserId, ct);

        // Separate statements after the lock: each sees what was committed while this one waited.
        var member = await FeedbackMembers.ByTokenAsync(tx, recording.MemberToken, ct);
        if (member is null)
        {
            return Recorded.Refused(await FeedbackMembers.RefusalAsync(tx, recording.MemberToken, ct));
        }

        if (member.UserId != asked.UserId)
        {
            throw new InvalidOperationException("The account of the member number changed while its feedback was being locked.");
        }

        if (await EarlierAsync(tx, reviewer, member.UserId, recording, ct) is { } earlier)
        {
            return earlier;
        }

        var item = await StoreAsync(tx, clock, reviewer, member.UserId, recording, ct);
        var notice = FeedbackRecord.NoticeOf(item.Id, member.Token, item.Text);
        await notices.SendAsync(tx, notice, ct);
        return new Recorded(item, true, null, notice);
    }

    /// <summary>What this reviewer already recorded with the clientId; null when nothing. The text is compared here, not in SQL: the column ignores letter case.</summary>
    public static async Task<Recorded?> EarlierAsync(DbTx tx, int reviewer, int userId, FeedbackRecording recording, CancellationToken ct)
    {
        var rows = await tx.ListAsync(
            $"select id, user_id, message::text as message, is_operational from platform.feedback where recorded_by = {reviewer} and client_id = {recording.ClientId.Value}::citext limit 1",
            row => (Id: row.Int("id"), UserId: row.IntOrNull("user_id"), Text: row.Text("message"), Operational: row.Bool("is_operational")),
            ct);
        if (rows.Count == 0)
        {
            return null;
        }

        var row = rows[0];
        var same = row.UserId == userId && row.Operational == recording.Operational && string.Equals(row.Text, recording.Text.Value, StringComparison.Ordinal);
        return same ? new Recorded(await FeedbackReview.ItemAsync(tx, row.Id, ct), false, null) : Recorded.Refused(OtherDetails);
    }

    private static async Task<(string Result, FeedbackNotice? Sent)> TellAsync(DbTx tx, IFeedbackNotice notices, TimeProvider clock, long id, FeedbackAsk ask, bool changed, CancellationToken ct)
    {
        if (!ask.TellSender)
        {
            return (TellResult.NotAsked, null);
        }

        if (!changed)
        {
            return (TellResult.AlreadyHandled, null);
        }

        var item = (await FeedbackReview.ItemAsync(tx, id, ct))!;
        if (item.ToldAt is not null)
        {
            return (TellResult.AlreadyTold, null);
        }

        if (item.AccountToken is not int token)
        {
            return (TellResult.NoAccount, null);
        }

        var notice = FeedbackReply.NoticeOf(item.Id, token, item.Text, ask.Note, ask.ReleasedVersion);
        await notices.SendAsync(tx, notice, ct);
        await tx.ExecuteAsync($"update platform.feedback set told_at = {clock.GetUtcNow()}, told_note = {ask.Note} where id = {id}", ct);
        return (TellResult.Told, notice);
    }

    private static async Task WriteAsync(DbTx tx, TimeProvider clock, long id, int reviewer, FeedbackAsk? ask, CancellationToken ct)
    {
        if (ask is not null)
        {
            await tx.ExecuteAsync($"update platform.feedback set handled_at = {clock.GetUtcNow()}, handled_by = {reviewer}, released_version = {ask.ReleasedVersion} where id = {id}", ct);
            return;
        }

        await tx.ExecuteAsync($"update platform.feedback set handled_at = null, handled_by = null, started_at = null, released_version = null where id = {id}", ct);
    }

    private static async Task<FeedbackReviewItem> StoreAsync(DbTx tx, TimeProvider clock, int reviewer, int userId, FeedbackRecording recording, CancellationToken ct)
    {
        var id = await tx.ScalarAsync<int>(
            $"""
            insert into platform.feedback (user_id, client_id, message, recorded_by, is_operational)
            values ({userId}, {recording.ClientId.Value}, {recording.Text.Value}, {reviewer}, {recording.Operational}) returning id
            """,
            ct) ?? throw new InvalidOperationException("The feedback insert returned no id");
        await Outbox.WriteAsync(tx, "platform.feedback_submitted", new FeedbackSubmitted(id, userId, clock.GetUtcNow()), PlatformJson.Default.FeedbackSubmitted, clock, ct);
        return (await FeedbackReview.ItemAsync(tx, id, ct))!;
    }
}
