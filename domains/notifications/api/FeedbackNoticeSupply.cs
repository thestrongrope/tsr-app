using System.Text.Json;
using Tsr.Notifications.Api.Domain;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api;

/// <summary>
/// Notifications' supply of platform's <see cref="IFeedbackNotice"/>: one inbox message to one member and a queued push for each of their devices. The sender is the system (0), so no reviewer is named,
/// and the inbox row has no link, so opening it shows the whole text. The criteria name the member, which is how <see cref="NotificationsErasure.EraseFeedbackNoticesAsync"/> finds the message again.
/// </summary>
internal sealed class FeedbackNoticeSupply : IFeedbackNotice
{
    public const string CriteriaType = "FEEDBACK_HANDLED";

    private static readonly Dictionary<string, string?> PushData = new() { ["type"] = "feedback_handled", ["action_link"] = "/notifications" };

    public Task SendAsync(DbTx tx, FeedbackNotice notice, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var criteria = new Dictionary<string, object?> { ["type"] = CriteriaType, ["feedback"] = notice.FeedbackId, ["member"] = notice.Token };
        return NotificationsCommands.AnnounceAsync(
            tx,
            new Announcement(notice.Title, notice.InboxBody, ActionLink: null, PushData["type"]!, notice.DedupeKey, [notice.Token])
            {
                Criteria = JsonSerializer.Serialize(criteria, NotificationsJson.Default.Answer),
                Data = PushData!,
                ReuseExisting = false,
                PushBody = notice.PushBody,
            },
            ct);
    }
}
