namespace Tsr.Notifications.Api.Domain;

/// <summary>The gateway's own status and body, untouched. A gateway that cannot be reached is 502.</summary>
internal sealed record NotifierAnswer(int Status, string Body)
{
    public static NotifierAnswer Unreachable { get; } = new(502, """{"error":"notifier unreachable"}""");
}

/// <summary>
/// The WhatsApp gateway (<c>hosts/notifier</c>): the session and one message at a time. It has no database and keeps no reminder, run or history; those are this domain's tables. The gateway is unauthenticated and reachable only on the compose network.
/// </summary>
internal interface INotifier
{
    Task<NotifierAnswer> StatusAsync(CancellationToken ct);

    Task<NotifierAnswer> QrAsync(CancellationToken ct);

    Task<NotifierAnswer> RelinkAsync(CancellationToken ct);

    Task<NotifierAnswer> LogoutAsync(CancellationToken ct);

    /// <summary><c>POST /send {mobile, text}</c>: 200 sent, 400 bad input, 409 not connected, 500 failure. <paramref name="mobile"/> is digits only. Never logged.</summary>
    Task<NotifierAnswer> SendAsync(string mobile, string text, CancellationToken ct);
}
