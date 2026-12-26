using System.Text.Json;
using Tsr.Shared.Api;

namespace Tsr.Platform.Api.Domain;

/// <summary>What a reviewer asked to record: the request's words, for whom, and whether a person does it (operational) rather than a change to the app.</summary>
internal sealed record FeedbackRecording(ClientId ClientId, long MemberToken, FeedbackText Text, bool Operational);

/// <summary>Recording a WhatsApp request as a member's feedback (issue 460): reading the body, and the message to the member.</summary>
internal static class FeedbackRecord
{
    public const string Title = "Your request to TSR";

    public static Result<FeedbackRecording> Read(JsonBody body)
    {
        ArgumentNullException.ThrowIfNull(body);
        var clientId = ClientId.Create(TextOf(body.Get("clientId")));
        if (!clientId.IsSuccess)
        {
            return Result.Fail<FeedbackRecording>(clientId.Error!);
        }

        if (body.Get("memberToken") is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt64(out var token) || token <= 0)
        {
            return Result.Fail<FeedbackRecording>("memberToken must be a member number");
        }

        // The database cannot store a NUL character.
        var raw = body.Get("text");
        if (raw.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.String) || TextOf(raw)?.Contains('\0', StringComparison.Ordinal) == true)
        {
            return Result.Fail<FeedbackRecording>("text must be text");
        }

        var text = FeedbackText.Create(TextOf(raw));
        if (!text.IsSuccess)
        {
            return Result.Fail<FeedbackRecording>(text.Error!);
        }

        var operational = body.Get("operational").ValueKind;
        if (operational is not (JsonValueKind.Undefined or JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False))
        {
            return Result.Fail<FeedbackRecording>("operational must be true or false");
        }

        return Result.Ok(new FeedbackRecording(clientId.Value!, token, text.Value!, operational == JsonValueKind.True));
    }

    /// <summary>The inbox quotes the whole request, the push only its start (as <see cref="FeedbackReply.NoticeOf"/>). It names no reviewer.</summary>
    public static FeedbackNotice NoticeOf(int feedbackId, int token, string text) =>
        new(feedbackId, token, Title, Body(text), Body(FeedbackReply.StartOf(text)), Recorded: true);

    private static string Body(string text) => $"We have recorded your request from WhatsApp: \"{text}\". You can follow it in the app under My feedback.";

    private static string? TextOf(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
