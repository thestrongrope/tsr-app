using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Tsr.Notifications.Api.Domain;

/// <summary>The body of <c>POST send</c> on the send-only gateway.</summary>
internal sealed record NotifierSend(
    [property: JsonPropertyName("mobile")] string Mobile,
    [property: JsonPropertyName("text")] string Text);

/// <summary>
/// The WhatsApp gateway over HTTP, 30 seconds a call as PHP's curl and 1 MB of answer at most (the client's settings). Every path is a literal, so a caller cannot steer a request
/// to another path; redirects are not followed (PHP's curl did not). Nothing sent or received is logged: bodies carry phone numbers, messages and the QR credential. A refusal to connect, a timeout
/// or an oversized answer is <see cref="NotifierAnswer.Unreachable"/> (PHP also appended curl's error text; that is left out, it names internal hosts).
/// </summary>
internal sealed class Notifier(HttpClient http, IOptions<NotifierSettings> settings) : INotifier
{
    public Task<NotifierAnswer> StatusAsync(CancellationToken ct) => SendAsync(HttpMethod.Get, "status", null, ct);

    public Task<NotifierAnswer> QrAsync(CancellationToken ct) => SendAsync(HttpMethod.Get, "qr", null, ct);

    public Task<NotifierAnswer> RelinkAsync(CancellationToken ct) => SendAsync(HttpMethod.Post, "relink", "{}", ct);

    public Task<NotifierAnswer> LogoutAsync(CancellationToken ct) => SendAsync(HttpMethod.Post, "logout", "{}", ct);

    public Task<NotifierAnswer> SendAsync(string mobile, string text, CancellationToken ct) =>
        SendAsync(HttpMethod.Post, "send", JsonSerializer.Serialize(new NotifierSend(mobile, text), NotificationsJson.Default.NotifierSend), ct);

    private async Task<NotifierAnswer> SendAsync(HttpMethod method, string relative, string? json, CancellationToken ct)
    {
        var baseUri = settings.Value.BaseUri;
        if (baseUri is null)
        {
            return NotifierAnswer.Unreachable;
        }

        using var request = new HttpRequestMessage(method, new Uri(baseUri, relative));
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        try
        {
            using var response = await http.SendAsync(request, ct);
            return new NotifierAnswer((int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
        }
        catch (HttpRequestException)
        {
            return NotifierAnswer.Unreachable;
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return NotifierAnswer.Unreachable;
        }
    }
}
