using System.Text.Json.Serialization;

namespace Tsr.Platform.Api.Domain;

/// <summary>One item as an AI app is answered it. <c>Note</c>, <c>ReleasedVersion</c> and <c>ToldAt</c> are what the sender was told; <c>Number</c> is their member number.</summary>
internal sealed record FoundFeedback(
    int Id, string Text, string Date, string State, string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Number,
    bool Operational,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReleasedVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToldAt)
{
    public static FoundFeedback Of(FeedbackReviewItem item) => new(
        item.Id, item.Text, item.CreatedAt, item.State, item.Sender.Name, item.AccountToken ?? item.Sender.Token, item.IsOperational, item.ToldNote, item.ReleasedVersion, item.ToldAt);
}

internal sealed record FoundFeedbackPage(
    IReadOnlyList<FoundFeedback> Items, int Total, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? NextOffset);
