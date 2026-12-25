using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api;

/// <summary>The message that tells a member their feedback is handled: the whole text for the inbox, a short one for the phone's notification. Both hold member-written text: never log them.</summary>
public sealed record FeedbackNotice(int FeedbackId, int Token, string Title, string InboxBody, string PushBody)
{
    internal const string DedupePrefix = "feedback-handled:";

    /// <summary>The key of the queued pushes. <see cref="PlatformCommands.EraseFeedbackAsync"/> finds them again by it.</summary>
    public string DedupeKey => DedupePrefix + FeedbackId.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// The port that delivers a <see cref="FeedbackNotice"/>. Notifications already references platform, so platform cannot call it (a project cycle): the port lives here and notifications supplies it.
/// </summary>
public interface IFeedbackNotice
{
    /// <summary>Records the message in the member's inbox and queues the pushes on the caller's transaction. A failure throws, so the caller's change is rolled back with it.</summary>
    Task SendAsync(DbTx tx, FeedbackNotice notice, CancellationToken ct);
}

/// <summary>The default when no domain supplies the port: it fails, so an item is never marked as told when nothing was sent.</summary>
internal sealed class NoFeedbackNotice : IFeedbackNotice
{
    public Task SendAsync(DbTx tx, FeedbackNotice notice, CancellationToken ct) =>
        throw new InvalidOperationException("No domain supplies the feedback notice to this process.");
}
