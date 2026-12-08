using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Tsr.Notifications.Api.Features.WhatsappLinkQr;
using Tsr.Shared.Api;

namespace Tsr.Notifications.Api.Domain;

[TestFixture]
internal sealed class NotifierTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Url { get; private set; }

        public string? Sent { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.Method + " " + request.RequestUri;
            Sent = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private static Notifier With(Handler handler, string? url = "http://notifier:3000") =>
        new(new HttpClient(handler), Options.Create(new NotifierSettings { Url = url }));

    [TestCase("http://notifier:3000", true)]
    [TestCase(null, true)]
    [TestCase("", true)]
    [TestCase("notifier:3000", false)]
    [TestCase("ftp://notifier", false)]
    [TestCase("http://notifier:3000/?x=1", false)]
    [TestCase("http://user:pw@notifier:3000", false)]
    public void The_notifier_setting_is_absent_or_an_http_url_without_query_or_user_info(string? url, bool valid) =>
        Assert.That(NotifierSettings.IsValid(url), Is.EqualTo(valid));

    [Test]
    public async Task Without_the_setting_every_call_is_unreachable_and_nothing_is_sent()
    {
        var handler = new Handler(HttpStatusCode.OK, "{}");

        var answer = await With(handler, null).StatusAsync(CancellationToken.None);

        Assert.That(answer, Is.EqualTo(NotifierAnswer.Unreachable));
        Assert.That(handler.Url, Is.Null);
    }

    [Test]
    public async Task A_message_is_posted_to_send_with_the_number_and_the_text()
    {
        var handler = new Handler(HttpStatusCode.OK, "{}");

        var answer = await With(handler).SendAsync("910000000001", "Salaam: 3 classes", CancellationToken.None);

        Assert.That(handler.Url, Is.EqualTo("POST http://notifier:3000/send"));
        Assert.That(handler.Sent, Is.EqualTo("""{"mobile":"910000000001","text":"Salaam: 3 classes"}"""));
        Assert.That(answer.Status, Is.EqualTo(200));
    }

    [TestCase("""{"connected":true,"awaiting_qr":false,"last_seen":"2026-12-08T10:00:00Z"}""", 200, true)]
    [TestCase("""{"connected":false,"awaiting_qr":true}""", 200, false)]
    [TestCase("""{"connected":"true"}""", 200, false)]
    [TestCase("""{}""", 200, false)]
    [TestCase("not json", 200, false)]
    [TestCase("""{"connected":true}""", 500, false)]
    public void The_gateway_is_connected_only_when_a_good_answer_says_connected_is_true(string body, int status, bool connected) =>
        Assert.That(NotifierGateway.IsConnected(new NotifierAnswer(status, body)), Is.EqualTo(connected));

    [TestCase(409, """{"error":"WhatsApp not connected"}""", "WhatsApp not connected")]
    [TestCase(500, """{"error":"send failed"}""", "send failed")]
    [TestCase(500, "{}", "The gateway answered 500.")]
    [TestCase(502, """{"error":"notifier unreachable"}""", "notifier unreachable")]
    [TestCase(400, "not json", "The gateway answered 400.")]
    public void A_failed_send_is_recorded_with_the_gateways_own_error_text(int status, string body, string expected) =>
        Assert.That(NotifierGateway.FailureText(new NotifierAnswer(status, body)), Is.EqualTo(expected));

    [Test]
    public void A_very_long_gateway_error_is_cut()
    {
        var text = NotifierGateway.FailureText(new NotifierAnswer(500, """{"error":"%s"}""".Replace("%s", new string('x', 1000), StringComparison.Ordinal)));

        Assert.That(text, Has.Length.EqualTo(NotifierGateway.MaxErrorText));
    }

    [Test]
    public void A_notifier_refusal_keeps_its_status_and_error_text()
    {
        var (_, refusal) = NotifierAsk.Interpret(new NotifierAnswer(400, """{"error":"gender must be one of gents, ladies"}"""));

        Assert.That(refusal, Is.Not.Null);
        Assert.That(NotifierAsk.Interpret(new NotifierAnswer(200, "[]")).Refusal, Is.Null);
    }

    [Test]
    public void A_qr_code_is_passed_on_only_while_it_is_fresh()
    {
        Assert.That(WhatsappLinkQrSlice.Interpret(new NotifierAnswer(200, """{"qr":"abc","generated_seconds_ago":10}"""))!.Qr, Is.EqualTo("abc"));
        var old = WhatsappLinkQrSlice.Interpret(new NotifierAnswer(200, """{"qr":"abc","generated_seconds_ago":61}"""))!;
        Assert.That(old.Qr, Is.Null);
        Assert.That(old.Stale, Is.True);
        Assert.That(WhatsappLinkQrSlice.Interpret(new NotifierAnswer(200, """{"qr":"abc"}"""))!.Qr, Is.Null);
        Assert.That(WhatsappLinkQrSlice.Interpret(new NotifierAnswer(200, """{"qr":"abc","generated_seconds_ago":-1}"""))!.Stale, Is.True);
        Assert.That(WhatsappLinkQrSlice.Interpret(new NotifierAnswer(404, "{}"))!.Stale, Is.False);
        Assert.That(WhatsappLinkQrSlice.Interpret(new NotifierAnswer(502, "{}")), Is.Null);
        Assert.That(WhatsappLinkQrSlice.Interpret(new NotifierAnswer(200, """{"qr":""}""")), Is.Null);
    }

    [TestCase("\0", true)]
    [TestCase("ok", false)]
    public void A_NUL_byte_in_text_to_forward_is_refused(string text, bool refused) =>
        Assert.That(NotifierAccess.TextProblem("message", text, 10) is not null, Is.EqualTo(refused));
}
