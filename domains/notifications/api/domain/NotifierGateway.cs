using System.Text.Json;

namespace Tsr.Notifications.Api.Domain;

/// <summary>
/// What a reminder run reads out of the WhatsApp gateway's answers: <c>GET /status</c> is <c>{connected, awaiting_qr, last_seen}</c>; <c>POST /send {mobile, text}</c> answers 200 sent, 400 bad input, 409 not connected, 500 failure.
/// A failed send is recorded with the gateway's own <c>error</c> text (Node recorded Baileys' error message). The gateway never echoes a number or a message text in an error; nothing here logs a body.
/// </summary>
internal static class NotifierGateway
{
    public const int MaxErrorText = 300;

    /// <summary>True only for an answer below 400 whose <c>connected</c> is the JSON value true. An unreachable gateway is not connected.</summary>
    public static bool IsConnected(NotifierAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (answer.Status >= 400)
        {
            return false;
        }

        var data = NotifierAsk.Decode(answer.Body);
        return data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("connected", out var connected)
            && connected.ValueKind == JsonValueKind.True;
    }

    /// <summary>The gateway's <c>error</c> text of a refused or failed send (at most <see cref="MaxErrorText"/> characters), or "The gateway answered N." when it gave none.</summary>
    public static string FailureText(NotifierAnswer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var data = NotifierAsk.Decode(answer.Body);
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("error", out var error)
            && error.ValueKind == JsonValueKind.String
            && error.GetString() is { Length: > 0 } text)
        {
            return text.Length <= MaxErrorText ? text : text[..MaxErrorText];
        }

        return $"The gateway answered {answer.Status}.";
    }
}
