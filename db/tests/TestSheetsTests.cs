using System.Collections.Concurrent;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NUnit.Framework;
using Tsr.Assessment.Api.Domain;

namespace Tsr.Db.Tests;

/// <summary>
/// Lane sheets: the quiz competition admin against a real database through the API as the limited role, with FAKE Google Sheets at the boundary (<see cref="FakeSheets"/>, shaped as PHP's
/// GoogleSheetsHelper returns ranges: rows of text, a row ends at its last non-empty cell, an empty range is no rows). Neither stack has Google credentials and no request goes to Google; Hurl proves the refusals and the
/// "sheet cannot be read" answers on both sides (domains/assessment/spec/tests/admin-quiz*.hurl), this proves everything past the boundary on the new API.
/// World: the admin 923001 holds the named grants quiz:admin and quiz:reset (no role holds them), 923002 only quiz:admin, 923003 only standard-mcqs:update (the MCQ page's permission, no quiz right), 923004 nothing. The quiz members are 923101 to 923110 (see <c>SeedQuizWorldAsync</c>).
/// </summary>
[TestFixture]
public sealed partial class TestSheetsTests
{
    private const int Admin = 923001;
    private const int AdminNoReset = 923002;
    private const int McqEditor = 923003;
    private const int Nobody = 923004;
    private const string SettingsSheet = "settings-sheet";
    private const string Busy = "Another quiz admin action is running. Try again in a moment.";

    private FakeSheets sheets = null!;
    private CaptureLogs logs = null!;
    private MembershipTestKit kit = null!;

    [SetUp]
    public async Task StartAsync()
    {
        await MembershipTestKit.ResetAsync();
        await TestDatabase.ExecuteAsync(
            "truncate access.user_permissions, platform.outbox, platform.outbound_messages, assessment.quiz_state, "
            + "notifications.user_notifications, notifications.notifications, notifications.user_devices, classes.class_students, classes.classes restart identity cascade");
        sheets = new FakeSheets();
        logs = new CaptureLogs();
        kit = new MembershipTestKit(services =>
        {
            services.AddSingleton<ISheets>(sheets);
            services.AddSingleton<IQuizRandom>(new FirstPick());
            services.AddSingleton<TimeProvider>(new FixedClock(DateTimeOffset.Parse("2026-12-02T06:30:00+00:00", System.Globalization.CultureInfo.InvariantCulture)));
            services.AddSingleton<ILoggerProvider>(logs);
            services.Configure<GoogleSheetsSettings>(settings => settings.QuizSettingsSheetId = SettingsSheet);
        });
        foreach (var (token, name) in Of((Admin, "Sheet Admin"), (AdminNoReset, "Sheet Quiz Only"), (McqEditor, "Sheet Mcq Editor"), (Nobody, "Sheet Nobody")))
        {
            await MembershipTestKit.AddMemberAsync(token, name, "1");
        }

        await Grant(Admin, "quiz:admin:all", "quiz:reset:all");
        await Grant(AdminNoReset, "quiz:admin:all");
        await Grant(McqEditor, "standard-mcqs:update:all");
    }

    [TearDown]
    public async Task StopAsync()
    {
        kit.Dispose();
        logs.Dispose();
        await TestDatabase.ExecuteAsync("truncate identity.token_aliases");
    }

    // ---------------------------------------------------------------- the fakes

    private sealed class FirstPick : IQuizRandom
    {
        public int Next(int maxExclusive) => 0;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Every log line the API wrote, to prove no member data reaches a log.</summary>
    private sealed class CaptureLogs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception) + (exception is null ? string.Empty : " " + exception));

        public void Dispose()
        {
        }
    }

    /// <summary>Google Sheets as PHP's helper returns it: a range key is "&lt;sheet id&gt;|&lt;range&gt;". A range nobody set is an empty range (no rows). A failing range throws as the real client does.</summary>
    private sealed class FakeSheets : ISheets
    {
        private readonly object gate = new();

        public Dictionary<string, List<List<string>>> Data { get; } = [];

        public HashSet<string> FailReads { get; } = [];

        public HashSet<string> FailWrites { get; } = [];

        public List<string> Reads { get; } = [];

        public List<(string Key, List<List<object?>> Rows)> Writes { get; } = [];

        /// <summary>Awaited at the start of every read (a test holds a request inside the sheet call with it).</summary>
        public Func<string, Task>? OnRead { get; set; }

        public TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<IReadOnlyList<IReadOnlyList<string>>> ReadAsync(string spreadsheetId, string range, CancellationToken ct)
        {
            var key = spreadsheetId + "|" + range;
            lock (gate)
            {
                Reads.Add(key);
            }

            ReadStarted.TrySetResult();
            if (OnRead is not null)
            {
                await OnRead(key).WaitAsync(ct);
            }

            if (FailReads.Contains(key))
            {
                throw new SheetsException("fake read failure");
            }

            return Data.TryGetValue(key, out var rows) ? [.. rows.Select(r => (IReadOnlyList<string>)r)] : [];
        }

        public Task WriteAsync(string spreadsheetId, string range, IReadOnlyList<IReadOnlyList<object?>> rows, CancellationToken ct)
        {
            var key = spreadsheetId + "|" + range;
            if (FailWrites.Contains(key))
            {
                throw new SheetsException("fake write failure");
            }

            lock (gate)
            {
                Writes.Add((key, [.. rows.Select(r => r.ToList())]));
            }

            return Task.CompletedTask;
        }

        public void Set(string sheetId, string range, params string[][] rows) => Data[sheetId + "|" + range] = [.. rows.Select(r => r.ToList())];
    }

    // ---------------------------------------------------------------- helpers

    private static T[] Of<T>(params T[] items) => items;

    private static Task Grant(int token, params string[] permissions) => TestDatabase.ExecuteAsync(
        "insert into access.user_permissions (user_id, permission, revoked_at) select u.id, p, null from identity.users u, unnest(array["
        + string.Join(",", permissions.Select(p => "'" + p + "'")) + "]) p where u.token = " + token);

    private Task<MembershipTestKit.Reply> Post(int caller, string path, string json = "{}") => kit.SendAsync(caller, HttpMethod.Post, path, json);

    private static async Task<JsonNode?> DocAsync(string name)
    {
        var row = await TestDatabase.RowAsync($"select document::text as doc from assessment.quiz_state where name = '{name}'");
        return row is null ? null : JsonNode.Parse(row["doc"]!);
    }

    private static Task<long> CountAsync(string table, string where = "true") => MembershipTestKit.CountAsync(table, where);

    private static Task<long> EventsAsync(string type) => CountAsync("platform.outbox", $"event_type = '{type}'");

    private static Task<long> AllEventsAsync() => CountAsync("platform.outbox");

    private static async Task<JsonNode> OnlyEventPayloadAsync(string type) =>
        JsonNode.Parse((await TestDatabase.RowAsync($"select payload::text as p from platform.outbox where event_type = '{type}'"))!["p"]!)!;

    private static Task PutDocAsync(string name, JsonNode document) => TestDatabase.ExecuteAsync(
        $"insert into assessment.quiz_state (name, document) values ('{name}', '{document.ToJsonString().Replace("'", "''", StringComparison.Ordinal)}'::jsonb) "
        + "on conflict (name) do update set document = excluded.document");

    /// <summary>A session-level advisory lock held by a second connection until disposed (the API's transaction locks share the key space).</summary>
    private static async Task<AsyncLock> HoldLockAsync(long key)
    {
        var connection = new NpgsqlConnection(TestDatabase.OwnerConnection);
        await connection.OpenAsync();
        await using (var command = new NpgsqlCommand($"select pg_advisory_lock({key})", connection))
        {
            await command.ExecuteScalarAsync();
        }

        return new AsyncLock(connection);
    }

    private sealed class AsyncLock(NpgsqlConnection connection) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await using (var command = new NpgsqlCommand("select pg_advisory_unlock_all()", connection))
            {
                await command.ExecuteScalarAsync();
            }

            await connection.DisposeAsync();
        }
    }
}
