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
        var template = list["events"]!.AsArray()[0]!.DeepClone();
        template["dates"]!.AsArray().Add(JsonNode.Parse("""{"calendar": "example-three", "date": "2027-04-20"}"""));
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

    private static JsonNode Calendar(JsonObject list, int index) => list["calendars"]![index]!;

    private static JsonArray Starts(JsonObject list, int calendar) => Calendar(list, calendar)["monthStarts"]!.AsArray();

    private static JsonArray Dates(JsonObject list, int index) => list["events"]![index]!["dates"]!.AsArray();

    private static void KeepFirst(JsonArray array, int count)
    {
        while (array.Count > count)
        {
            array.RemoveAt(array.Count - 1);
        }
    }

    /// <summary>The sample with <paramref name="count"/> calendars: the extra ones are TSR kind, with no dates.</summary>
    private static string WithCalendars(int count) => Changed(list =>
    {
        var calendars = list["calendars"]!.AsArray();
        for (var n = calendars.Count + 1; n <= count; n++)
        {
            var one = calendars[0]!.DeepClone();
            one["id"] = string.Create(CultureInfo.InvariantCulture, $"extra-{n}");
            one["name"] = string.Create(CultureInfo.InvariantCulture, $"Extra {n}");
            calendars.Add(one);
        }
    });

    /// <summary>The sample with <paramref name="count"/> month starts in the third calendar, from month 1 of 1449, 29 and 30 days apart by turns.</summary>
    private static string WithMonthStarts(int count) => Changed(list =>
    {
        var starts = Starts(list, 2);
        starts.Clear();
        var startsOn = new DateOnly(2027, 6, 6);
        for (var n = 0; n < count; n++)
        {
            starts.Add((JsonNode)Start(1449 + (n / 12), (n % 12) + 1, startsOn));
            startsOn = startsOn.AddDays(n % 2 == 0 ? 30 : 29);
        }
    });

    private static JsonObject Start(int year, int month, DateOnly startsOn) =>
        new() { ["year"] = year, ["month"] = month, ["startsOn"] = startsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };

    /// <summary>The sample with <paramref name="count"/> dates, one day after another, for its first event.</summary>
    private static string WithDates(int count) => Changed(list =>
    {
        var dates = Dates(list, 0);
        dates.Clear();
        for (var n = 0; n < count; n++)
        {
            var date = new DateOnly(2027, 4, 1).AddDays(n).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            dates.Add((JsonNode)new JsonObject { ["calendar"] = "example-one", ["date"] = date });
        }
    });

    /// <summary>The sample's third calendar with months 1 and <paramref name="second"/> of 1449 only, that many days apart.</summary>
    private static string WithTwoStarts(int second, int days) => Changed(list =>
    {
        var starts = Starts(list, 2);
        starts.Clear();
        var first = new DateOnly(2027, 6, 6);
        starts.Add((JsonNode)Start(1449, 1, first));
        starts.Add((JsonNode)Start(1449, second, first.AddDays(days)));
    });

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

    private static JsonObject Empty() => new() { ["calendars"] = new JsonArray(), ["events"] = new JsonArray() };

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
            events[0]!["dates"]![0]!["date"] = "2027-04-21";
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
        yield return Change("an invalid date", l => Dates(l, 0)[0]!["date"] = "2027-02-30", "not a readable list");
        yield return Change("a missing title", l => l["events"]![0]!.AsObject().Remove("title"), "not a readable list");
        yield return Change("version 2", l => l["version"] = 2, "version is not 1");
        yield return Change("no list of calendars", l => l.Remove("calendars"), "not a readable list");
        yield return Change("no calendars", l => l["calendars"] = new JsonArray(), "a list is empty");
        yield return List("2001 events", () => WithEvents(2001), "over 2000 events");
        yield return List("21 calendars", () => WithCalendars(21), "over 20 calendars");

        const string calendar = "a calendar is not valid";
        const string repeatedCalendar = "a blank or repeated calendar id or name";
        yield return Change("a null calendar", l => l["calendars"]![0] = null, calendar);
        yield return Change("a long calendar id", l => Calendar(l, 0)["id"] = new string('i', 51), calendar);
        yield return Change("a long calendar name", l => Calendar(l, 0)["name"] = new string('n', 301), calendar);
        yield return Change("a blank calendar kind", l => Calendar(l, 0)["kind"] = " ", calendar);
        yield return Change("a long calendar kind", l => Calendar(l, 0)["kind"] = new string('k', 21), calendar);
        yield return Change("a NUL in a calendar name", l => Calendar(l, 0)["name"] = "a\0b", calendar);
        yield return Change("no followedByDefault", l => Calendar(l, 0).AsObject().Remove("followedByDefault"), "not a readable list");
        yield return Change("a blank calendar id", l => Calendar(l, 0)["id"] = " ", repeatedCalendar);
        yield return Change("a blank calendar name", l => Calendar(l, 0)["name"] = " ", repeatedCalendar);
        yield return Change("a repeated calendar id", l => Calendar(l, 0)["id"] = "example-one", repeatedCalendar);
        yield return Change("a repeated calendar name", l => Calendar(l, 0)["name"] = "Example calendar one", repeatedCalendar);
        yield return Change("no default printed calendar", l => Calendar(l, 1)["followedByDefault"] = false, "no default printed calendar with a month start");
        yield return Change("a default printed calendar with no month start", l => Starts(l, 1).Clear(), "no default printed calendar with a month start");
        yield return Change("two default printed calendars", l => Calendar(l, 2)["followedByDefault"] = true, "more than one default printed calendar");

        yield return Change("a null month start", l => Starts(l, 1)[0] = null, "a month start is not valid");
        yield return Change("a month start in month 0", l => Starts(l, 2)[0]!["month"] = 0, "a month start is not valid");
        yield return Change("a repeated month start", l => Starts(l, 1)[1]!["month"] = 11, "a month start is repeated");
        const string apart = "month starts are not 29 or 30 days a month";
        yield return Change("a bad month gap", l => Starts(l, 2)[1]!["startsOn"] = "2027-05-09", apart);
        yield return Change("a bad gap over a new year", l => Starts(l, 1)[2]!["startsOn"] = "2027-06-04", apart);
        yield return List("two months in 57 days", () => WithTwoStarts(3, 57), apart);
        yield return List("two months in 61 days", () => WithTwoStarts(3, 61), apart);
        yield return List("five months in 144 days", () => WithTwoStarts(6, 144), apart);
        yield return List("a later month that starts first", () => WithTwoStarts(3, -29), apart);
        yield return List("121 month starts", () => WithMonthStarts(121), "over 120 month starts in a calendar");
        yield return List("41 dates for an event", () => WithDates(41), "an event is not valid");
        yield return Change("a long event id", l => l["events"]![1]!["id"] = new string('i', 201), "an event is not valid");

        const string invalid = "an event is not valid";
        const string repeatedId = "a blank or repeated event id";
        yield return Change("a repeated id", l => l["events"]![1]!["id"] = "example-occasion-a", repeatedId);
        yield return Change("a blank id", l => l["events"]![1]!["id"] = " ", repeatedId);
        yield return Change("a null event", l => l["events"]![1] = null, invalid);
        yield return Change("a blank title", l => l["events"]![0]!["title"] = " ", invalid);
        yield return Change("a long title", l => l["events"]![0]!["title"] = new string('t', 301), invalid);
        yield return Change("a blank event kind", l => l["events"]![0]!["kind"] = " ", invalid);
        yield return Change("a long event kind", l => l["events"]![0]!["kind"] = new string('k', 21), invalid);
        yield return Change("a NUL in a title", l => l["events"]![0]!["title"] = "a\0b", invalid);
        foreach (var code in UnsafeCharacters)
        {
            var text = $"a{(char)code}b";
            var at = string.Create(CultureInfo.InvariantCulture, $"U+{code:X4} in");
            yield return Change($"{at} a calendar id", l => Calendar(l, 0)["id"] = text, calendar);
            yield return Change($"{at} a calendar name", l => Calendar(l, 0)["name"] = text, calendar);
            yield return Change($"{at} a calendar kind", l => Calendar(l, 0)["kind"] = text, calendar);
            yield return Change($"{at} an event id", l => l["events"]![1]!["id"] = text, invalid);
            yield return Change($"{at} a title", l => l["events"]![0]!["title"] = text, invalid);
            yield return Change($"{at} an event kind", l => l["events"]![0]!["kind"] = text, invalid);
        }
        yield return Change("a blank mark", l => l["events"]![0]!["mark"] = " ", invalid);
        yield return Change("a long mark", l => l["events"]![0]!["mark"] = new string('m', 21), invalid);
        yield return Change("a NUL in a mark", l => l["events"]![0]!["mark"] = "a\0b", invalid);
        yield return Change("a mark that is not text", l => l["events"]![0]!["mark"] = 1, "not a readable list");
        yield return Change("no hijri member", l => l["events"]![0]!.AsObject().Remove("hijri"), "not a readable list");
        yield return Change("no hijri date for a printed date", l => l["events"]![0]!["hijri"] = null, invalid);
        yield return Change("a Hijri day 31", l => l["events"]![0]!["hijri"]!["day"] = 31, invalid);
        yield return Change("a Hijri month 13", l => l["events"]![0]!["hijri"]!["month"] = 13, invalid);
        yield return Change("no dates", l => Dates(l, 0).Clear(), invalid);
        yield return Change("a null date", l => Dates(l, 0)[0] = null, invalid);
        yield return Change("a date of an unknown calendar", l => Dates(l, 0)[0]!["calendar"] = "example-none", invalid);
        yield return Change("a repeated calendar and date", l => Dates(l, 0)[1]!["calendar"] = "example-one", invalid);
    }

    [Test]
    public async Task Twenty_calendars_and_an_unknown_calendar_kind_are_accepted()
    {
        var list = JsonNode.Parse(WithCalendars(20))!.AsObject();
        Calendar(list, 0)["kind"] = "example-unknown";

        await TickAsync(list.ToJsonString());

        var (_, body) = await GetAsync();
        AssertSameJson(body, Answer(list.ToJsonString()));
    }

    // Control characters, the two line separators and the characters that turn the direction of text (CAL-R8).
    private static readonly int[] UnsafeCharacters =
        [0x09, 0x0A, 0x7F, 0x85, 0x2028, 0x2029, 0x202A, 0x202B, 0x202C, 0x202D, 0x202E, 0x2066, 0x2067, 0x2068, 0x2069];

    private static IEnumerable<TestCaseData> Accepted()
    {
        TestCaseData List(string name, Func<string> list) => new TestCaseData(list()).SetArgDisplayNames(name);
        TestCaseData Change(string name, Action<JsonObject> change) => List(name, () => Changed(change));

        // Only example-three's one event goes: a printed calendar may have no date at all.
        yield return Change("a printed calendar with no event date", l => l["events"]!.AsArray().RemoveAt(7));
        yield return List("two months in 58 days", () => WithTwoStarts(3, 58));
        yield return List("two months in 60 days", () => WithTwoStarts(3, 60));
        yield return List("five months in 145 days", () => WithTwoStarts(6, 145));
        yield return List("120 month starts", () => WithMonthStarts(120));
        yield return List("40 dates for an event", () => WithDates(40));
        yield return Change("an event id of 200 characters", l => l["events"]![1]!["id"] = new string('i', 200));

        // CAL-R54: a list from before the marks, and a mark a later app may know.
        yield return Change("no mark on any event", l => l["events"]!.AsArray().ToList().ForEach(e => e!.AsObject().Remove("mark")));
        yield return Change("an unknown mark", l => l["events"]![0]!["mark"] = "example-unknown");

        // The zero-width non-joiner and joiner, which Urdu and Persian use.
        yield return Change("zero-width joiners", l =>
        {
            Calendar(l, 1)["name"] = "a\u200Cb\u200Dc";
            l["events"]![0]!["title"] = "a\u200Cb\u200Dc";
        });
    }

    [TestCaseSource(nameof(Accepted))]
    public async Task A_list_at_a_limit_of_the_rules_is_accepted(string list)
    {
        await TickAsync(list);

        var row = await RowAsync();
        Assert.That((row!["cause"], row["accepted_at"] is null), Is.EqualTo(((string?)null, false)));
        var (_, body) = await GetAsync();
        AssertSameJson(body, Answer(list));
    }

    // The half rule compares with the last accepted list, so an inflated one refuses the normal one until it is set aside (docs/operations.md).
    [Test]
    public async Task After_a_wrongly_accepted_list_setting_the_document_to_null_lets_the_normal_one_in()
    {
        await TickAsync(WithEvents(99));
        await TickAsync(Sample());
        Assert.That((await RowAsync())!["cause"], Is.EqualTo("under half the events of the last list"));

        await TestDatabase.ExecuteAsync("update content.event_calendar set document = null where id = 1;");
        var (status, emptied) = await GetAsync();
        await TickAsync(Sample());

        var (_, restored) = await GetAsync();
        Assert.That(status, Is.EqualTo(HttpStatusCode.OK));
        AssertSameJson(emptied, Empty());
        AssertSameJson(restored, Answer(Sample()));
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

    // The sample has 5 and 6 month starts in two calendars: 11 in all, so 5 are under half and 6 are not.
    [Test]
    public async Task Under_half_the_month_starts_of_all_calendars_of_the_last_list_is_refused()
    {
        await TickAsync(Sample());

        await TickAsync(Changed(list => Starts(list, 2).Clear()));

        Assert.That((await RowAsync())!["cause"], Is.EqualTo("under half the month starts of the last list"));
    }

    [Test]
    public async Task Half_the_month_starts_counted_over_all_calendars_is_accepted()
    {
        await TickAsync(Sample());

        await TickAsync(Changed(list => KeepFirst(Starts(list, 2), 1)));

        Assert.That((await RowAsync())!["cause"], Is.Null);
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
