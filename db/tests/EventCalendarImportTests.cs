using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;
using Tsr.Content.Api.Domain;

namespace Tsr.Db.Tests;

/// <summary>
/// The import of the event calendar (CAL-R7, CAL-R8) and <c>GET /calendar</c>, against a real database as the limited role, over a stub HTTP handler and a fixed clock:
/// a tick is called directly, never the timer loop, and no test calls a real source. The lists are the invented sample of content's spec and variations of it.
/// </summary>
public sealed class EventCalendarImportTests
{
    private const string SourceUrl = "https://calendar.example.invalid/events.json";

    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class CaptureLog : ILogger
    {
        public ConcurrentQueue<(LogLevel Level, string Line)> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue((logLevel, formatter(state, exception)));
    }

    private sealed class StubHandler(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Uri?> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.Add(request.RequestUri);
            return Task.FromResult(answer());
        }
    }

    private sealed class StubClients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.That(name, Is.EqualTo(EventCalendarImport.ClientName));
            var client = new HttpClient(handler, disposeHandler: false);
            EventCalendarImport.Configure(client);
            return client;
        }
    }

    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2026-12-22T10:00:00+00:00", CultureInfo.InvariantCulture);

    private MovableClock clock = null!;
    private CaptureLog log = null!;
    private WebApplicationFactory<Program> factory = null!;

    [SetUp]
    public async Task StartAsync()
    {
        clock = new MovableClock(T0);
        log = new CaptureLog();
        factory = TestApi.Create();
        await TestDatabase.ExecuteAsync("truncate content.event_calendar");
    }

    [TearDown]
    public void Stop() => factory.Dispose();

    private static string Sample() => File.ReadAllText(Path.Combine(TestDatabase.RepoRoot(), "domains", "content", "spec", "calendar.sample.json"));

    private static JsonObject SampleObject() => JsonNode.Parse(Sample())!.AsObject();

    /// <summary>The sample with <paramref name="count"/> invented events in place of its own.</summary>
    private static string WithEvents(int count)
    {
        var list = SampleObject();
        var template = list["events"]!.AsArray()[0]!;
        var events = new JsonArray();
        for (var n = 1; n <= count; n++)
        {
            var one = template.DeepClone().AsObject();
            one["id"] = string.Create(CultureInfo.InvariantCulture, $"example-{n}");
            events.Add((JsonNode)one);
        }

        list["events"] = events;
        return list.ToJsonString();
    }

    private static string Changed(Action<JsonObject> change)
    {
        var list = SampleObject();
        change(list);
        return list.ToJsonString();
    }

    private static HttpResponseMessage Json(string text, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };

    private async Task<StubHandler> TickAsync(Func<HttpResponseMessage> answer, string? url = SourceUrl)
    {
        var handler = new StubHandler(answer);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [EventCalendarImport.UrlSetting] = url })
            .Build();
        await EventCalendarImport.TickAsync(
            factory.Services.GetRequiredService<NpgsqlDataSource>(), new StubClients(handler), configuration, clock, log, CancellationToken.None);
        return handler;
    }

    private Task<StubHandler> TickAsync(string list) => TickAsync(() => Json(list));

    private static Task<Dictionary<string, string?>?> RowAsync() => TestDatabase.RowAsync(
        "select document::text as document, jsonb_array_length(document->'events') as events, accepted_at, last_failure_at, last_failure_cause::text as cause from content.event_calendar where id = 1");

    private static DateTimeOffset Instant(string? text) => DateTimeOffset.Parse(text!, CultureInfo.InvariantCulture);

    private async Task<(HttpStatusCode Status, string Body)> GetAsync(bool signedIn = true)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/calendar");
        var headers = signedIn
            ? TestApi.SignedInAs("uid-calendar", "calendar.reader@example.invalid")
            : [new KeyValuePair<string, string>(TestApi.Outcome, "missing")];
        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static void AssertSameJson(string actual, JsonNode expected) =>
        Assert.That(JsonNode.DeepEquals(JsonNode.Parse(actual), expected), Is.True, actual);

    private static JsonObject Answer(string list)
    {
        var answer = JsonNode.Parse(list)!.AsObject();
        answer.Remove("version");
        return answer;
    }

    private static JsonObject Empty() => new() { ["monthStarts"] = new JsonArray(), ["events"] = new JsonArray() };

    [Test]
    public async Task The_first_list_is_accepted_and_the_route_answers_it_without_the_version()
    {
        var handler = await TickAsync(Sample());

        var row = await RowAsync();
        var (status, body) = await GetAsync();

        Assert.Multiple(() =>
        {
            Assert.That(handler.Asked.Select(a => a?.AbsoluteUri), Is.EqualTo((string[])[SourceUrl]));
            Assert.That(Instant(row!["accepted_at"]), Is.EqualTo(T0));
            Assert.That(row["last_failure_at"], Is.Null);
            Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
            AssertSameJson(body, Answer(Sample()));
            Assert.That(log.Lines.Where(l => l.Level >= LogLevel.Warning), Is.Empty);
        });
    }

    [Test]
    public async Task A_second_list_with_a_moved_an_added_and_a_withdrawn_event_replaces_the_first()
    {
        await TickAsync(Sample());
        var second = Changed(list =>
        {
            var events = list["events"]!.AsArray();
            events[0]!["date"] = "2027-04-21";
            var added = events[1]!.DeepClone().AsObject();
            added["id"] = "example-quiz-b";
            events.RemoveAt(2);
            events.Add((JsonNode)added);
        });

        clock.Now = T0.AddHours(1);
        await TickAsync(second);

        var (_, body) = await GetAsync();
        AssertSameJson(body, Answer(second));
        Assert.That(Instant((await RowAsync())!["accepted_at"]), Is.EqualTo(clock.Now));
    }

    [Test]
    public async Task An_unchanged_list_moves_the_time_it_was_accepted()
    {
        await TickAsync(Sample());

        clock.Now = T0.AddHours(1);
        await TickAsync(Sample());

        Assert.That(Instant((await RowAsync())!["accepted_at"]), Is.EqualTo(clock.Now));
    }

    private static IEnumerable<TestCaseData> Refused()
    {
        TestCaseData Case(string name, Func<HttpResponseMessage> answer, string cause) => new TestCaseData(answer, cause).SetArgDisplayNames(name);
        TestCaseData List(string name, Func<string> list, string cause) => Case(name, () => Json(list()), cause);
        TestCaseData Change(string name, Action<JsonObject> change, string cause) => List(name, () => Changed(change), cause);

        yield return List("no events", () => WithEvents(0), "a list is empty");
        yield return List("49 events after 99", () => WithEvents(49), "under half the events of the last list");
        yield return Case("a 500", () => Json(WithEvents(99), HttpStatusCode.InternalServerError), "source answered 500");
        yield return Case("a redirect", () => Json(WithEvents(99), HttpStatusCode.Found), "source answered 302");
        yield return Case("a timeout", () => throw new TaskCanceledException("timed out"), "source not read: TaskCanceledException");
        yield return Case("over 1 MB", () => Json(new string(' ', EventCalendarImport.MaxBytes) + WithEvents(99)), "source not read: HttpRequestException");
        yield return List("broken JSON", () => "{\"version\": 1, \"events\": [", "not a readable list");
        yield return Change("an invalid date", l => l["events"]![0]!["date"] = "2027-02-30", "not a readable list");
        yield return Change("a missing title", l => l["events"]![0]!.AsObject().Remove("title"), "not a readable list");
        yield return Change("version 2", l => l["version"] = 2, "version is not 1");
        yield return Change("no list of month starts", l => l.Remove("monthStarts"), "not a readable list");
        yield return Change("no month starts", l => l["monthStarts"] = new JsonArray(), "a list is empty");
        yield return List("2001 events", () => WithEvents(2001), "over 2000 events");
        yield return Change("a repeated id", l => l["events"]![1]!["id"] = "example-occasion-a", "a blank or repeated event id");
        yield return Change("a blank id", l => l["events"]![1]!["id"] = " ", "a blank or repeated event id");
        yield return Change("a null event", l => l["events"]![1] = null, "an event is not valid");
        yield return Change("a blank title", l => l["events"]![0]!["title"] = " ", "an event is not valid");
        yield return Change("a long title", l => l["events"]![0]!["title"] = new string('t', 301), "an event is not valid");
        yield return Change("a long kind", l => l["events"]![0]!["kind"] = new string('k', 21), "an event is not valid");
        yield return Change("a NUL in a title", l => l["events"]![0]!["title"] = "a\0b", "an event is not valid");
        yield return Change("a Hijri day 31", l => l["events"]![0]!["hijri"]!["day"] = 31, "an event is not valid");
        yield return Change("a Hijri month 13", l => l["events"]![0]!["hijri"]!["month"] = 13, "an event is not valid");
        yield return Change("a null source", l => l["events"]![0]!["sources"]![0] = null, "an event is not valid");
        yield return Change("a month start in month 0", l => l["monthStarts"]![0]!["month"] = 0, "a month start is not valid");
        yield return Change("a repeated month start", l => l["monthStarts"]![1]!["month"] = 11, "a month start is repeated");
        yield return Change("a bad month gap", l => l["monthStarts"]![1]!["startsOn"] = "2027-05-09", "a month is not 29 or 30 days");
        yield return Change("a bad gap over a new year", l => l["monthStarts"]![2]!["startsOn"] = "2027-06-04", "a month is not 29 or 30 days");
    }

    [TestCaseSource(nameof(Refused))]
    public async Task A_refused_read_keeps_the_last_list_and_records_why(Func<HttpResponseMessage> answer, string cause)
    {
        await TickAsync(WithEvents(99));
        var before = await RowAsync();

        clock.Now = T0.AddHours(1);
        await TickAsync(answer);

        var after = await RowAsync();
        Assert.Multiple(() =>
        {
            Assert.That(after!["events"], Is.EqualTo("99"));
            Assert.That(after["document"], Is.EqualTo(before!["document"]));
            Assert.That(after["accepted_at"], Is.EqualTo(before["accepted_at"]));
            Assert.That(Instant(after["last_failure_at"]), Is.EqualTo(clock.Now));
            Assert.That(after["cause"], Is.EqualTo(cause));
            Assert.That(log.Lines.Count(l => l.Level == LogLevel.Warning), Is.EqualTo(1));
            Assert.That(log.Lines.Single(l => l.Level == LogLevel.Warning).Line, Does.Contain(cause));
        });
    }

    [Test]
    public async Task Half_the_events_of_the_last_list_is_accepted()
    {
        await TickAsync(WithEvents(99));

        await TickAsync(WithEvents(50));

        var row = await RowAsync();
        Assert.That((row!["events"], row["last_failure_at"]), Is.EqualTo(("50", (string?)null)));
    }

    [Test]
    public async Task Under_half_the_month_starts_of_the_last_list_is_refused()
    {
        await TickAsync(Sample());

        await TickAsync(Changed(list =>
        {
            var starts = list["monthStarts"]!.AsArray();
            while (starts.Count > 2)
            {
                starts.RemoveAt(starts.Count - 1);
            }
        }));

        Assert.That((await RowAsync())!["cause"], Is.EqualTo("under half the month starts of the last list"));
    }

    [Test]
    public async Task A_later_success_sets_the_time_accepted_after_the_failure()
    {
        await TickAsync(Sample());
        clock.Now = T0.AddHours(1);
        await TickAsync(() => Json("x", HttpStatusCode.InternalServerError));

        clock.Now = T0.AddHours(2);
        await TickAsync(Sample());

        var row = await RowAsync();
        Assert.That(Instant(row!["accepted_at"]), Is.GreaterThan(Instant(row["last_failure_at"])));
    }

    [Test]
    public async Task A_failure_before_any_list_is_recorded_and_the_route_answers_two_empty_lists()
    {
        await TickAsync(() => Json("x", HttpStatusCode.NotFound));

        var row = await RowAsync();
        var (_, body) = await GetAsync();

        Assert.That((row!["document"], row["accepted_at"], row["cause"]), Is.EqualTo(((string?)null, (string?)null, "source answered 404")));
        AssertSameJson(body, Empty());
    }

    [Test]
    public async Task Before_the_first_import_the_route_answers_two_empty_lists()
    {
        var (status, body) = await GetAsync();

        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        AssertSameJson(body, Empty());
    }

    [Test]
    public async Task Without_sign_in_the_route_answers_401_with_a_detail()
    {
        var (status, body) = await GetAsync(signedIn: false);

        Assert.That(status, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(JsonNode.Parse(body)!["detail"]!.GetValue<string>(), Is.Not.Empty);
    }

    [TestCase("")]
    [TestCase("  ")]
    public async Task With_the_setting_set_to_nothing_no_call_is_made(string url)
    {
        var handler = await TickAsync(() => Json(Sample()), url);

        Assert.That(handler.Asked, Is.Empty);
        Assert.That(await RowAsync(), Is.Null);
        Assert.That(log.Lines, Is.Empty);
    }

    [Test]
    public async Task Without_the_setting_the_public_address_is_asked()
    {
        var handler = await TickAsync(() => Json(Sample()), url: null);

        Assert.That(handler.Asked.Single()!.AbsoluteUri, Is.EqualTo(EventCalendarImport.DefaultUrl));
    }

    [TestCase("events.json")]
    [TestCase("file:///etc/hostname")]
    public async Task An_address_that_is_not_http_is_a_recorded_failure(string url)
    {
        var handler = await TickAsync(() => Json(Sample()), url);

        Assert.That(handler.Asked, Is.Empty);
        Assert.That((await RowAsync())!["cause"], Is.EqualTo("source address not valid"));
    }

    [Test]
    public void The_client_has_a_10_second_timeout_a_1_MB_cap_and_names_itself()
    {
        using var client = new HttpClient();

        EventCalendarImport.Configure(client);

        Assert.That((client.Timeout, client.MaxResponseContentBufferSize), Is.EqualTo((TimeSpan.FromSeconds(10), 1024L * 1024)));
        Assert.That(client.DefaultRequestHeaders.UserAgent.ToString(), Is.Not.Empty);
    }
}
