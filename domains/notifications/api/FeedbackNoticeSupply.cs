using System.Globalization;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api;

/// <summary>
/// Notifications' supply of platform's <see cref="IFeedbackNotice"/>: one inbox message to one member and a queued push for each of their devices. The sender is the system (0), so no reviewer is named,
/// and the inbox row has no link, so opening it shows the whole text. The criteria name the member, which is how <see cref="NotificationsErasure.EraseFeedbackNoticesAsync"/> finds the message again.
/// </summary>
internal sealed class FeedbackNoticeSupply : IFeedbackNotice
{
    /// <summary>
    /// How the stored criteria of these messages start, and how they end for one member. Queries match this text: a <c>jsonb</c> cast fails on some JSON the column accepts (<c>\u0000</c>), and one such row would
    /// then break the query for everyone. The marker means "about one member's feedback": the message that a request was recorded has it too, so the send history leaves it out and account deletion finds it.
    /// </summary>
    public const string CriteriaStart = "{\"type\":\"FEEDBACK_HANDLED\",";

    private static Dictionary<string, string> PushData(string type) => new() { ["type"] = type, ["action_link"] = "/notifications" };

    public static string CriteriaEnd(int member) => string.Create(CultureInfo.InvariantCulture, $",\"member\":{member}}}");

    public Task SendAsync(DbTx tx, FeedbackNotice notice, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(notice);
        var type = notice.Recorded ? "feedback_recorded" : "feedback_handled";
        return NotificationsCommands.AnnounceAsync(
            tx,
            new Announcement(notice.Title, notice.InboxBody, ActionLink: null, type, notice.DedupeKey, [notice.Token])
            {
                Criteria = string.Create(CultureInfo.InvariantCulture, $"{CriteriaStart}\"feedback\":{notice.FeedbackId}{CriteriaEnd(notice.Token)}"),
                Data = PushData(type),
                ReuseExisting = false,
                PushBody = notice.PushBody,
            },
            ct);
    }
}
