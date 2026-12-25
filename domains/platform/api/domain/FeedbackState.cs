namespace Tsr.Platform.Api.Domain;

/// <summary>The state of a feedback item (issue 459), worked out from two times and never stored: <c>handled_at</c>, which older apps set too, wins over <c>started_at</c>.</summary>
internal static class FeedbackState
{
    public const string Received = "received";
    public const string InProgress = "in_progress";
    public const string Closed = "closed";

    public static string Of(DateTimeOffset? handledAt, DateTimeOffset? startedAt)
    {
        if (handledAt is not null)
        {
            return Closed;
        }

        return startedAt is null ? Received : InProgress;
    }
}
