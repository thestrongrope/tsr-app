using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Domain;

/// <summary>
/// One import of the event calendar (CAL-R7, CAL-R8): read the source's list, check it, and keep it as the one row of <c>content.event_calendar</c>.
/// A read that fails, a list with a fault (<see cref="EventCalendarRules"/>), or one with under half the events or month starts of the last keeps the last list,
/// records when and why, and logs one warning. It sends nothing outward and holds no database connection during the call to the source.
/// The source is <see cref="DefaultUrl"/> unless the setting <see cref="UrlSetting"/> names another; set to nothing, nothing is asked (every test stack sets it so).
/// </summary>
internal static partial class EventCalendarImport
{
    public const string ClientName = "event-calendar";

    public const string UrlSetting = "TSR_EVENT_CALENDAR_URL";

    public const string DefaultUrl = "https://calendar.thestrongrope.com/events.json";

    public const int MaxBytes = 1024 * 1024;

    private const int RowId = 1;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The bounds of one call. The registration and the tests both use it.</summary>
    public static void Configure(HttpClient client)
    {
        client.Timeout = Timeout;
        client.MaxResponseContentBufferSize = MaxBytes;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("calendar-import/1.0");
    }

    /// <summary>The handler of the named client: a redirect is an answer, never a second request to another host.</summary>
    public static HttpMessageHandler Handler() => new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = Timeout };

    public static async Task TickAsync(NpgsqlDataSource source, IHttpClientFactory clients, IConfiguration configuration, TimeProvider clock, ILogger log, CancellationToken ct)
    {
        var url = configuration[UrlSetting] ?? DefaultUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        var read = await ReadAsync(clients, url, ct);
        if (!read.IsSuccess)
        {
            await KeepAsync(source, read.Error!, clock, log, ct);
            return;
        }

        var list = read.Value!;
        var fault = EventCalendarRules.Fault(list) ?? await ShrunkAsync(source, list, ct);
        if (fault is not null)
        {
            await KeepAsync(source, fault, clock, log, ct);
            return;
        }

        await AcceptAsync(source, new EventCalendar(list.Calendars, list.Events), clock, ct);
    }

    private static async Task<Result<EventCalendarList>> ReadAsync(IHttpClientFactory clients, string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var address) || (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp))
        {
            return Result.Fail<EventCalendarList>("source address not valid");
        }

        try
        {
            using var client = clients.CreateClient(ClientName);
            using var response = await client.GetAsync(address, ct);
            if (!response.IsSuccessStatusCode)
            {
                return Result.Fail<EventCalendarList>(string.Create(CultureInfo.InvariantCulture, $"source answered {(int)response.StatusCode}"));
            }

            return Parse(await response.Content.ReadAsByteArrayAsync(ct));
        }
        catch (Exception failure) when (failure is HttpRequestException || (failure is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // The type name only: an exception's message can hold the address or text of the source.
            return Result.Fail<EventCalendarList>("source not read: " + failure.GetType().Name);
        }
    }

    private static Result<EventCalendarList> Parse(byte[] body)
    {
        const string unreadable = "not a readable list";
        try
        {
            using var stream = new MemoryStream(body);
            var list = JsonSerializer.Deserialize(stream, ContentJson.Default.EventCalendarList);
            return list is null ? Result.Fail<EventCalendarList>(unreadable) : Result.Ok(list);
        }
        catch (Exception failure) when (failure is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a string holding half of a surrogate pair.
            return Result.Fail<EventCalendarList>(unreadable);
        }
    }

    /// <summary>The half rule, counted from the stored list: a source that lost much of its content is not believed.</summary>
    private static async Task<string?> ShrunkAsync(NpgsqlDataSource source, EventCalendarList list, CancellationToken ct)
    {
        var last = await source.ListAsync(
            $"""
                select jsonb_array_length(document->'events') as "Events",
                    (select coalesce(sum(jsonb_array_length(calendar->'monthStarts')), 0)::int from jsonb_array_elements(document->'calendars') as calendar) as "MonthStarts"
                from content.event_calendar
                where id = {RowId} and document is not null
                """,
            row => (Events: row.Int("Events"), MonthStarts: row.Int("MonthStarts")),
            ct);
        if (last.Count == 0)
        {
            return null;
        }

        if (list.Events.Count * 2 < last[0].Events)
        {
            return "under half the events of the last list";
        }

        return list.Calendars.Sum(calendar => calendar.MonthStarts.Count) * 2 < last[0].MonthStarts ? "under half the month starts of the last list" : null;
    }

    private static async Task AcceptAsync(NpgsqlDataSource source, EventCalendar calendar, TimeProvider clock, CancellationToken ct)
    {
        var document = JsonSerializer.Serialize(calendar, ContentJson.Default.EventCalendar);
        _ = await source.ExecuteAsync(
            $"""
                insert into content.event_calendar (id, document, accepted_at) values ({RowId}, {document}::jsonb, {clock.GetUtcNow()})
                on conflict (id) do update set document = excluded.document, accepted_at = excluded.accepted_at
                """,
            ct);
    }

    private static async Task KeepAsync(NpgsqlDataSource source, string cause, TimeProvider clock, ILogger log, CancellationToken ct)
    {
        _ = await source.ExecuteAsync(
            $"""
                insert into content.event_calendar (id, last_failure_at, last_failure_cause) values ({RowId}, {clock.GetUtcNow()}, {cause})
                on conflict (id) do update set last_failure_at = excluded.last_failure_at, last_failure_cause = excluded.last_failure_cause
                """,
            ct);
        LogKept(log, cause);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Event calendar import: kept the last list: {Cause}")]
    private static partial void LogKept(ILogger logger, string cause);
}
