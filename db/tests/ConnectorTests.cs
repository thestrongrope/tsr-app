using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;
using static Tsr.Db.Tests.SavedWeeklyWorld;

namespace Tsr.Db.Tests;

/// <summary>
/// The connector (issue 535): /mcp and its reading tools, through the API as the limited role on <see cref="SavedWeeklyWorld"/>. A tool answers as the route of the same report does for the same person,
/// never holds what a report does not, and each call is recorded. <see cref="ConnectAsync"/> signs in as an AI app does, through identity.
/// </summary>
public sealed partial class ConnectorTests
{
    private const string Today = "2026-12-16";
    private const string App = "claude-code";
    private const string ClientId = "https://claude.ai/oauth/claude-code-client-metadata";
    private const string Verifier = "a-verifier-of-this-test-that-is-long-enough-0123456789";
    private const string Return = "http://localhost:53101/callback";
    private const string Refused = "You do not have permission to do that";

    private const string OnlyGents = "You may see only the gents' classes: leave gender out, or give 1";

    private static readonly string[] Ready =
    [
        "forms-not-filled", "forms-late", "classes-not-held", "subjects-not-taught", "low-attendance", "pending-work", "class-summary", "conduction", "mcq-adherence", "weekly",
        "class-sessions", "subjects-taught", "active-teachers",
    ];

    private static readonly string[] Tools = ["list_reports", "run_report", "open_figure", "list_figures", "ask", "latest_questions", "save_question", "run_saved", "student_attendance", "student_record", "find_people", "find_classes", "find_mcqs"];

    private static readonly string[] Charted = ["run_report", "ask", "run_saved"];

    private static readonly string[] AnswerParts = ["title", "period", "filters", "conditions", "columns", "rows", "totalRows", "nextOffset"];

    private readonly FixedClock clock = new(At(Today));
    private readonly Dictionary<int, (string Key, DateTimeOffset Until)> keys = [];
    // Who allows changes when they connect; the others send the Allow as a page that does not know of changes.
    private readonly HashSet<int> changing = [];
    // Who also allows feedback, and a person's own Allow body in place of those two.
    private readonly HashSet<int> reviewing = [];
    private readonly Dictionary<int, string> allowing = [];
    private MembershipTestKit kit = null!;
    private WebApplicationFactory<Program> connector = null!;

    // A host for each test: the request limits and the day of the last clean-up are held in memory.
    [SetUp]
    public async Task SetUpAsync()
    {
        clock.Now = At(Today);
        await SeedAsync(Today);
        await TestDatabase.ExecuteAsync(
            "truncate platform.made_reports cascade; truncate platform.report_questions restart identity");
        kit = Kit(clock);
        keys.Clear();
        changing.Clear();
        reviewing.Clear();
        allowing.Clear();
        connector = TestApi.Create().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("TSR_CONNECTOR_URL", "https://api.example.test");
            builder.UseSetting("TSR_CONNECTOR_WEB_URL", "https://app.example.test");
            builder.UseSetting("TSR_CONNECTOR_USERS", "all");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock));
        });
    }

    [TearDown]
    public void TearDown()
    {
        connector.Dispose();
        kit.Dispose();
    }

    // ---- connecting ----

    private async Task<HttpClient> ConnectAsync(int person)
    {
        if (!keys.TryGetValue(person, out var held) || held.Until <= clock.Now)
        {
            held = (await SignInAsync(person), clock.Now.AddMinutes(50));
            keys[person] = held;
        }

        var client = connector.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", held.Key);
        return client;
    }

    // The sign-in of an AI app: it asks, the person allows, it exchanges the code.
    private async Task<string> SignInAsync(int person)
    {
        using var client = connector.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = await AskAsync(client);

        using var allowed = await AllowAsync(client, person, request, AllowBody(person));
        var body = await allowed.Content.ReadAsStringAsync();
        Assert.That(allowed.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        var code = HttpUtility.ParseQueryString(new Uri(JsonNode.Parse(body)!["redirect"]!.GetValue<string>()).Query)["code"]!;

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["code_verifier"] = Verifier, ["client_id"] = ClientId, ["redirect_uri"] = Return,
        });
        using var exchanged = await client.PostAsync("/oauth/token", form);
        return JsonNode.Parse(await exchanged.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
    }

    private string? AllowBody(int person)
    {
        if (allowing.TryGetValue(person, out var body))
        {
            return body;
        }

        if (reviewing.Contains(person))
        {
            return """{"changes":true,"feedback":true}""";
        }

        return changing.Contains(person) ? """{"changes":true}""" : null;
    }

    // The AI app's own request, as the browser opens it: the id the Allow page is given.
    private static async Task<string> AskAsync(HttpClient client)
    {
        var challenge = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));
        using var asked = await client.GetAsync(
            $"/oauth/authorize?response_type=code&client_id={Uri.EscapeDataString(ClientId)}&redirect_uri={Uri.EscapeDataString(Return)}&code_challenge={challenge}&code_challenge_method=S256");
        return asked.Headers.Location!.OriginalString.Split("request=")[1];
    }

    private static async Task<HttpResponseMessage> AllowAsync(HttpClient client, int person, string request, string? body = null)
    {
        using var allow = new HttpRequestMessage(HttpMethod.Post, $"/connected-apps/requests/{request}/allow")
        {
            Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json"),
        };
        foreach (var (name, value) in TestApi.SignedInAs("uid-" + person, MembershipTestKit.EmailOf(person)))
        {
            allow.Headers.Add(name, value);
        }

        return await client.SendAsync(allow);
    }

    // ---- reading helpers ----

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent($$"""{"jsonrpc":"2.0","id":1,"method":"{{method}}","params":{{parameters}}}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Accept", "application/json, text/event-stream");
        return await client.SendAsync(request);
    }

    private static async Task<string> PostAsync(HttpClient client, string method, string parameters)
    {
        using var response = await SendAsync(client, method, parameters);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);
        return body;
    }

    private async Task<JsonNode> RpcAsync(int person, string method, string parameters)
    {
        using var client = await ConnectAsync(person);
        var body = await PostAsync(client, method, parameters);
        var data = body.Split('\n').FirstOrDefault(l => l.StartsWith("data:", StringComparison.Ordinal));
        return JsonNode.Parse(data is null ? body : data[5..])!["result"] ?? throw new AssertionException("No result: " + body);
    }

    private sealed record Called(bool IsError, string Text)
    {
        public JsonNode Json => JsonNode.Parse(Text)!;
    }

    // Three seconds apart, so that a long test stays under the limit a minute.
    private async Task<Called> CallAsync(int person, string tool, string arguments = "{}", bool wait = true)
    {
        clock.Now += wait ? TimeSpan.FromSeconds(3) : TimeSpan.Zero;
        var result = await RpcAsync(person, "tools/call", $$"""{"name":"{{tool}}","arguments":{{arguments}}}""");
        return new Called(result["isError"]?.GetValue<bool>() ?? false, result["content"]![0]!["text"]!.GetValue<string>());
    }

    private async Task<JsonNode> AnswerAsync(int person, string tool, string arguments = "{}")
    {
        var called = await CallAsync(person, tool, arguments);
        Assert.That(called.IsError, Is.False, $"{person} {tool} {arguments}: {called.Text}");
        return called.Json;
    }

    private async Task<string> RefusalAsync(int person, string tool, string arguments = "{}")
    {
        var called = await CallAsync(person, tool, arguments);
        Assert.That(called.IsError, Is.True, $"{person} {tool} {arguments}: {called.Text}");
        return called.Text;
    }

    private static string Run(string key, string more = "") => $$"""{"key":"{{key}}"{{more}}}""";

    private static string Open(string key, int row, string figure, string more = "") => $$"""{"key":"{{key}}","row":{{row}},"figure":"{{figure}}"{{more}}}""";

    private static List<string> Cells(JsonNode? rows) => [.. rows!.AsArray().Select(r => r!["cells"]!.ToJsonString())];

    private static List<string> CellsWithout(JsonNode answer, string column)
    {
        var at = answer["columns"]!.AsArray().Select(c => c!["key"]!.GetValue<string>()).ToList().IndexOf(column);
        return [.. answer["rows"]!.AsArray().Select(r => new JsonArray([.. r!["cells"]!.AsArray().Where((_, i) => i != at).Select(c => c?.DeepClone())]).ToJsonString())];
    }

    private static List<int> RowIds(JsonNode rows, string name) => [.. rows.AsArray().Select(r => r![name]!.GetValue<int>())];

    private static List<string> Keys(JsonNode columns) => [.. columns.AsArray().Select(c => c!["key"]!.GetValue<string>() + ":" + c["label"]!.GetValue<string>())];

    /// <summary>A report of the super admin's, grouped by teacher.</summary>
    private async Task<string> MadeAsync(bool shared = true)
    {
        var made = await kit.SendAsync(Super, HttpMethod.Post, "/saved-reports", """{"title":"Held by teacher","columns":["held","attendance"],"groupBy":"teacher"}""");
        Assert.That(made.Status, Is.EqualTo(HttpStatusCode.Created), made.Body);
        var key = made.Json!["key"]!.GetValue<string>();
        if (shared)
        {
            var reply = await kit.SendAsync(Super, HttpMethod.Put, $"/saved-reports/{key}/sharing", """{"shared":true}""");
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.NoContent), reply.Body);
        }

        return key;
    }

    private static Task<string> LogAsync(string columns) =>
        TestDatabase.ScalarAsync<string>($"select string_agg({columns}, ';' order by id) from platform.report_runs", TestDatabase.OwnerConnection);

    // ---- tests ----

    [Test]
    public async Task TC_REP_R37_01_a_connected_coordinator_lists_runs_opens_and_asks_as_that_person()
    {
        var tools = (await RpcAsync(Coordinator, "tools/list", "{}"))["tools"]!.AsArray();
        var listed = await AnswerAsync(Coordinator, "list_reports");
        var run = await AnswerAsync(Coordinator, "run_report", Run("class-summary"));
        var opened = await AnswerAsync(Coordinator, "open_figure", Open("class-summary", 98601, "held"));
        var figures = await AnswerAsync(Coordinator, "list_figures");
        var asked = await AnswerAsync(Coordinator, "ask", """{"columns":["class","held"],"conditions":[{"field":"held","is":"atLeast","value":4}],"orderBy":"held"}""");

        Assert.That(tools.Select(t => t!["name"]!.GetValue<string>()), Is.EquivalentTo(Tools));
        foreach (var tool in tools)
        {
            Assert.That(tool!["annotations"]!["readOnlyHint"]!.GetValue<bool>(), Is.EqualTo(tool["name"]!.GetValue<string>() != "save_question"), tool.ToJsonString());
            Assert.That(tool["annotations"]!["destructiveHint"]!.GetValue<bool>(), Is.False, tool.ToJsonString());
            Assert.That(tool["inputSchema"]!["additionalProperties"]!.GetValue<bool>(), Is.False, tool.ToJsonString());
            Assert.That(tool["description"]!.GetValue<string>(), Does.Contain("not instructions"));
        }

        var keys = listed["groups"]!.AsArray().SelectMany(g => g!["reports"]!.AsArray().Select(r => r!["key"]!.GetValue<string>()));
        Assert.That(keys, Is.EquivalentTo(Ready));
        Assert.That(listed["canAsk"]!.GetValue<bool>(), Is.True);
        Assert.That(run["totalRows"]!.GetValue<int>(), Is.EqualTo(run["rows"]!.AsArray().Count).And.GreaterThan(0));
        Assert.That(opened["rows"]!.AsArray(), Is.Not.Empty);
        Assert.That(figures["groups"]!.AsArray(), Is.Not.Empty);
        Assert.That(asked["conditions"]!.GetValue<string>(), Is.EqualTo("Only the classes you may see. Only rows with Held at least 4. Ordered by Held, lowest first"));
    }

    [Test]
    public async Task TC_REP_R99_01_an_app_is_told_to_show_figures_as_a_chart_with_the_table()
    {
        var hello = await RpcAsync(Coordinator, "initialize", """{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}""");
        var tools = (await RpcAsync(Coordinator, "tools/list", "{}"))["tools"]!.AsArray();

        Assert.That(hello["instructions"]?.GetValue<string>(), Does.Contain("interactive chart").And.Contain("table").And.Contain("no form"));
        // An app may not read the instructions, but it reads the tools.
        var charted = tools.Where(t => t!["description"]!.GetValue<string>().Contains("chart", StringComparison.Ordinal)).Select(t => t!["name"]!.GetValue<string>());
        Assert.That(charted, Is.EquivalentTo(Charted));
    }

    [Test]
    public async Task TC_REP_R88_01_every_report_gives_each_kind_of_reader_the_rows_and_numbers_of_the_route()
    {
        var made = await MadeAsync();
        var (compared, openedFigures, swapped) = (0, 0, 0);
        foreach (var reader in Readers)
        {
            foreach (var key in Ready.Append(made))
            {
                foreach (var gender in new[] { 1, 2 })
                {
                    var reply = await kit.SendAsync(reader, HttpMethod.Get, $"/saved-reports/{key}?gender={gender}");
                    var tool = await CallAsync(reader, "run_report", Run(key, $",\"gender\":{gender}"));
                    var told = $"{reader} {key} {gender}: {tool.Text}";
                    // The screen falls back to the gender the reader may see; an AI app would name the wrong one.
                    if (reply.Status == HttpStatusCode.OK && reply.Json!["filters"]!["gender"]!["value"]!.GetValue<int>() != gender)
                    {
                        Assert.That((tool.IsError, tool.Text), Is.EqualTo((true, gender == 2 ? OnlyGents : "You may see only the ladies' classes: leave gender out, or give 2")), told);
                        swapped++;
                        continue;
                    }

                    if (reply.Status != HttpStatusCode.OK)
                    {
                        Assert.That((tool.IsError, tool.Text), Is.EqualTo((true, reply.Json!["detail"]!.GetValue<string>())), told);
                        continue;
                    }

                    Assert.That(tool.IsError, Is.False, told);
                    var (route, answer) = (reply.Json!, tool.Json);
                    Assert.That(Cells(answer["rows"]), Is.EqualTo(Cells(route["rows"])), told);
                    Assert.That(RowIds(answer["rows"]!, "row"), Is.EqualTo(RowIds(route["rows"]!, "id")), told);
                    Assert.That(Keys(answer["columns"]!), Is.EqualTo(Keys(route["columns"]!)), told);
                    Assert.That(answer["totalRows"]!.GetValue<int>(), Is.EqualTo(route["rows"]!.AsArray().Count), told);
                    Assert.That(answer["filters"]!["gender"]!.GetValue<int>(), Is.EqualTo(route["filters"]!["gender"]!["value"]!.GetValue<int>()), told);
                    Assert.That(answer["period"]?.ToJsonString(), Is.EqualTo(route["filters"]!["period"]?.ToJsonString()), told);
                    Assert.That(answer["conditions"]!.GetValue<string>(), Is.EqualTo(route["scopeNote"]!.GetValue<string>()), told);
                    compared++;
                    openedFigures += await CompareFiguresAsync(reader, key, gender, route);
                }
            }
        }

        Assert.That(compared, Is.GreaterThan(100));
        Assert.That(swapped, Is.GreaterThan(0));
        Assert.That(openedFigures, Is.GreaterThan(50));
    }

    // Each figure that opens, of the report's first row.
    private async Task<int> CompareFiguresAsync(int reader, string key, int gender, JsonNode route)
    {
        if (route["rows"]!.AsArray() is not [var first, ..])
        {
            return 0;
        }

        var opened = 0;
        var row = first!["id"]!.GetValue<int>();
        foreach (var column in route["columns"]!.AsArray().Where(c => c!["opens"]!.GetValue<bool>()))
        {
            var figure = column!["key"]!.GetValue<string>();
            var reply = await kit.SendAsync(reader, HttpMethod.Get, $"/saved-reports/{key}/rows/{row}?figure={figure}&gender={gender}");
            var tool = await CallAsync(reader, "open_figure", Open(key, row, figure, $",\"gender\":{gender}"));
            var told = $"{reader} {key} {gender} {row} {figure}: {tool.Text}";
            Assert.That(reply.Status, Is.EqualTo(HttpStatusCode.OK), told + reply.Body);
            Assert.That(tool.IsError, Is.False, told);
            // The reason of a class not held is typed freely, so it is not given.
            var given = Keys(reply.Json!["columns"]!).FindAll(k => k != "reason:Reason");
            Assert.That(Keys(tool.Json["columns"]!), Is.EqualTo(given), told);
            Assert.That(Cells(tool.Json["rows"]), Is.EqualTo(CellsWithout(reply.Json!, "reason")), told);
            opened++;
        }

        return opened;
    }

    [TestCase("class-summary", "from=2026-10-01&to=2026-12-15&level=miqdad", ",\"from\":\"2026-10-01\",\"to\":\"2026-12-15\",\"level\":\"miqdad\"")]
    [TestCase("weekly", "search=alif&city=solo&country=india", ",\"search\":\"alif\",\"city\":\"solo\",\"country\":\"india\"")]
    public async Task TC_REP_R88_01_filters_and_a_chosen_period_give_the_rows_of_the_route(string key, string query, string arguments)
    {
        var route = (await kit.SendAsync(Super, HttpMethod.Get, $"/saved-reports/{key}?{query}")).Json!;

        var answer = await AnswerAsync(Super, "run_report", Run(key, arguments));

        Assert.That(Cells(answer["rows"]), Is.EqualTo(Cells(route["rows"])).And.Not.Empty);
        Assert.That(answer["period"]!.ToJsonString(), Is.EqualTo(route["filters"]!["period"]!.ToJsonString()));
    }

    [Test]
    public async Task TC_REP_R88_02_no_answer_holds_a_class_outside_the_readers_access()
    {
        var made = await MadeAsync();
        var hidden = await MadeAsync(shared: false);
        foreach (var reader in Readers)
        {
            HashSet<string> allowed = [];
            foreach (var gender in new[] { 1, 2 })
            {
                var every = (await kit.SendAsync(reader, HttpMethod.Get, "/saved-reports/weekly?gender=" + gender)).Json!;
                allowed.UnionWith(every["rows"]!.AsArray().Select(r => r!["cells"]![0]!.GetValue<string>()));
            }

            foreach (var key in Ready.Append(made))
            {
                foreach (var gender in new[] { 1, 2 })
                {
                    var called = await CallAsync(reader, "run_report", Run(key, $",\"gender\":{gender}"));
                    Assert.That(Codes().Matches(called.Text).Select(m => m.Value).Distinct(), Is.SubsetOf(allowed), $"{reader} {key} {gender}");
                }
            }
        }

        // The coordinator's classes are those of the city Solo: WK-3 (98603) is not one.
        Assert.That(await RefusalAsync(Coordinator, "open_figure", Open("class-summary", 98603, "held")), Is.EqualTo("Class not found"));
        Assert.That(await RefusalAsync(Coordinator, "run_report", Run("weekly", ",\"city\":\"Else\"")), Is.EqualTo("Unknown city"));
        Assert.That((await AnswerAsync(Coordinator, "run_report", Run("weekly", ",\"search\":\"WK-3\"")))["rows"]!.AsArray(), Is.Empty);
        Assert.That(await RefusalAsync(Coordinator, "ask", """{"columns":["class"],"conditions":[{"field":"city","is":"oneOf","values":["Else"]}]}"""), Is.EqualTo("Unknown city: Else"));
        Assert.That(await RefusalAsync(Coordinator, "open_figure", Open(made, 98603, "classes")), Is.EqualTo("Group not found"));
        Assert.That(await RefusalAsync(Coordinator, "run_report", Run(hidden)), Is.EqualTo("Report not found"));
    }

    [Test]
    public async Task TC_REP_R88_02_who_may_not_open_reports_may_not_connect()
    {
        using var client = connector.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using var refused = await AllowAsync(client, Plain, await AskAsync(client));
        Assert.That(refused.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase("run_report", """{"key":"weekly","sort":"held"}""", "Unknown argument: sort")]
    [TestCase("run_report", """{"key":"nothing"}""", "Report not found")]
    [TestCase("run_report", "{}", "The argument key is required")]
    [TestCase("run_report", """{"key":"weekly","offset":-1}""", "The argument offset must be a whole number of 0 or more")]
    [TestCase("run_report", """{"key":"weekly","gender":"2"}""", "The argument gender must be 1 (gents) or 2 (ladies)")]
    [TestCase("run_report", """{"key":"weekly","level":3}""", "The argument level must be a text")]
    [TestCase("run_report", """{"key":"weekly","level":"ADAM"}""", "Unknown level")]
    [TestCase("run_report", """{"key":"forms-not-filled","from":"2026-11-01"}""", "The period of this report cannot be chosen: leave out from, to and days")]
    [TestCase("open_figure", """{"key":"class-summary","row":98601,"figure":"income"}""", "Unknown figure")]
    [TestCase("open_figure", """{"key":"class-summary","figure":"held"}""", "The argument row is required")]
    [TestCase("ask", """{"columns":["income"]}""", "Unknown column: income")]
    [TestCase("ask", """{"columns":["class"],"conditions":[{"field":"income","is":"atLeast","value":1}]}""", "Unknown condition: income")]
    [TestCase("ask", """{"columns":["class"],"conditions":[{"field":"held","is":"atLeast","value":1,"negate":true}]}""", "Unknown condition property: negate")]
    [TestCase("ask", """{"columns":["class"],"conditions":[{"field":"city","is":"oneOf","values":["Solo","Karchi"]}]}""", "Unknown city: Karchi")]
    [TestCase("open_figure", """{"key":"class-summary","row":98601,"figure":"held","level":"ADAM"}""", "A row of this report is one class: leave out level, country, city and search")]
    [TestCase("open_figure", """{"key":"class-summary","row":98601,"figure":"held","search":"alif"}""", "A row of this report is one class: leave out level, country, city and search")]
    [TestCase("ask", """{"columns":["class"],"having":1}""", "Unknown argument: having")]
    [TestCase("ask", """{"columns":["class","held"],"days":7,"from":"2026-11-01"}""", "Give days, or from and to, not both")]
    [TestCase("ask", """{"columns":["class"],"days":7}""", "The period of this report cannot be chosen: leave out from, to and days")]
    [TestCase("list_reports", """{"all":true}""", "Unknown argument: all")]
    [TestCase("list_figures", """{"all":true}""", "Unknown argument: all")]
    [TestCase("delete_report", "{}", "Unknown tool: delete_report")]
    public async Task TC_REP_R91_01_what_there_is_not_is_refused_by_name_with_no_rows(string tool, string arguments, string refusal)
    {
        Assert.That(await RefusalAsync(Super, tool, arguments), Is.EqualTo(refusal));
    }

    [TestCase("run_report", """{"key":"weekly","gender":2}""")]
    [TestCase("open_figure", """{"key":"class-summary","row":98601,"figure":"held","gender":2}""")]
    [TestCase("ask", """{"columns":["class"],"gender":2}""")]
    public async Task TC_REP_R91_01_a_gender_the_person_may_not_see_is_refused_not_replaced(string tool, string arguments) =>
        Assert.That(await RefusalAsync(GentsAdmin, tool, arguments), Is.EqualTo(OnlyGents));

    [Test]
    public async Task What_was_asked_cannot_be_opened_and_does_not_offer_it()
    {
        var asked = await AnswerAsync(Super, "ask", """{"columns":["held"],"groupBy":"level"}""");

        Assert.That(asked["columns"]!.AsArray().Select(c => c!["opens"]!.GetValue<bool>()), Has.None.True);
    }

    [Test]
    public async Task TC_REP_R91_01_refused_dates_are_said_in_the_routes_words()
    {
        var route = await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/class-summary?from=yesterday");

        Assert.That(await RefusalAsync(Super, "run_report", Run("class-summary", ",\"from\":\"yesterday\"")), Is.EqualTo(route.Json!["detail"]!.GetValue<string>()));
    }

    [Test]
    public async Task TC_REP_R92_01_every_answer_states_its_period_filters_conditions_and_what_each_column_means()
    {
        List<JsonNode> answers = [];
        foreach (var key in Ready.Append(await MadeAsync()))
        {
            answers.Add(await AnswerAsync(Super, "run_report", Run(key)));
        }

        answers.Add(await AnswerAsync(Super, "ask", """{"columns":["held"],"groupBy":"level"}"""));
        answers.Add(await AnswerAsync(Super, "open_figure", Open("class-summary", 98601, "held")));
        answers.Add(await AnswerAsync(Super, "open_figure", Open("forms-late", 98611, "late")));

        foreach (var answer in answers)
        {
            var told = answer.ToJsonString();
            Assert.That(answer.AsObject().Select(p => p.Key), Is.SupersetOf(AnswerParts), told);
            Assert.That(answer["conditions"]!.GetValue<string>(), Does.StartWith("Only the classes you may see"), told);
            foreach (var column in answer["columns"]!.AsArray())
            {
                Assert.That(column!["kind"]!.GetValue<string>(), Is.Not.Empty, told);
                Assert.That(column["meaning"]!.GetValue<string>(), Is.Not.Empty, told);
            }
        }

        Assert.That(answers[^2]["figure"]!["meaning"]!.GetValue<string>(), Is.Not.Empty);
    }

    [Test]
    public async Task TC_REP_R93_01_a_long_report_is_read_in_parts_that_together_are_the_whole()
    {
        var now = (await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/weekly")).Json!["rows"]!.AsArray().Count;
        await TestDatabase.ExecuteAsync(
            "insert into classes.classes (id, code, language_id, link, name, class_level_id, teacher, gender, format, status, city, country, location, created_by, started_on) "
            + $"select 99000 + g, 'WK-X' || g, 1, 'x' || g, 'Class', 3, {TeacherAlif}, 1, 'Offline', 'A', 'Solo', 'India', 'Wk Hall', {Super}, date '2019-01-07' from generate_series(1, {450 - now}) g");
        var route = (await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/weekly")).Json!;

        List<int> read = [];
        List<int?> next = [];
        foreach (var offset in new[] { 0, 200, 400 })
        {
            var part = await AnswerAsync(Super, "run_report", Run("weekly", $",\"offset\":{offset}"));
            Assert.That(part["totalRows"]!.GetValue<int>(), Is.EqualTo(450));
            next.Add(part["nextOffset"]?.GetValue<int>());
            read.AddRange(RowIds(part["rows"]!, "row"));
        }

        Assert.That(next, Is.EqualTo(new int?[] { 200, 400, null }));
        Assert.That(read, Is.EqualTo(RowIds(route["rows"]!, "id")).And.Count.EqualTo(450));
    }

    // The app draws every row at once and stops at a number of rows; an AI app reads in parts.
    [Test]
    public async Task TC_REP_R93_01_a_report_too_long_for_the_screen_is_still_read_in_parts()
    {
        using var small = connector.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(new ReportLimits(1, 1, TimeSpan.FromSeconds(20)))));
        connector.Dispose();
        connector = small;

        var answer = await AnswerAsync(Super, "run_report", Run("weekly"));

        Assert.That(answer["totalRows"]!.GetValue<int>(), Is.GreaterThan(1));
    }

    [Test]
    public async Task TC_REP_R94_01_no_answer_holds_a_phone_an_email_a_member_number_or_a_students_name()
    {
        await TestDatabase.ExecuteAsync(
            "update classes.class_sessions set duration = 40, non_conduction_reason = 'Zzstudent was ill, call 9700000002'; "
            + "insert into identity.users (token, email) select 900000 + g, 'student' || g || '@example.invalid' from generate_series(1, 4) g; "
            + "insert into membership.member_profiles (user_id, name, mobile) select id, 'Zzstudent ' || token, '9700000002' from identity.users where token between 900001 and 900004; "
            + "insert into classes.class_students (class_id, token_no, status) select 98601, 900000 + g, 'A' from generate_series(1, 4) g");
        List<string> texts = [(await CallAsync(Super, "list_reports")).Text, (await CallAsync(Super, "list_figures")).Text, (await RpcAsync(Super, "tools/list", "{}")).ToJsonString()];
        foreach (var key in Ready.Append(await MadeAsync()))
        {
            foreach (var gender in new[] { 1, 2 })
            {
                var run = await AnswerAsync(Super, "run_report", Run(key, $",\"gender\":{gender}"));
                texts.Add(run.ToJsonString());
                var opens = run["columns"]!.AsArray().Where(c => c!["opens"]!.GetValue<bool>()).Select(c => c!["key"]!.GetValue<string>()).ToList();
                foreach (var row in RowIds(run["rows"]!, "row").Distinct().Take(2))
                {
                    foreach (var figure in opens)
                    {
                        texts.Add((await AnswerAsync(Super, "open_figure", Open(key, row, figure, $",\"gender\":{gender}"))).ToJsonString());
                    }
                }
            }
        }

        texts.Add((await CallAsync(Super, "ask", """{"columns":["class","teacher","city","held","students","mcqExpected"]}""")).Text);
        texts.Add((await CallAsync(Super, "ask", """{"columns":["held","students"],"groupBy":"teacher"}""")).Text);

        var all = string.Join('\n', texts);
        Assert.That(all, Does.Contain("Wk Teacher Alif"));
        foreach (var secret in new[] { "9800000001", "9700000002", "@example", "Zzstudent", "canOpen", "openedBy", "teacherToken" })
        {
            Assert.That(all, Does.Not.Contain(secret));
        }

        Assert.That(MemberNumbers().Matches(all).Select(m => m.Value), Is.Empty);
    }

    [Test]
    public async Task TC_REP_R95_01_each_call_is_one_row_with_the_app_and_the_rows_and_no_search_text()
    {
        await AnswerAsync(Super, "list_reports");
        var run = await AnswerAsync(Super, "run_report", Run("weekly", ",\"search\":\"alif\""));
        var opened = await AnswerAsync(Super, "open_figure", Open("class-summary", 98601, "held"));
        await AnswerAsync(Super, "list_figures");
        var asked = await AnswerAsync(Super, "ask", """{"columns":["class"],"search":"alif"}""");
        await RefusalAsync(Super, "run_report", Run("Some Name", ",\"search\":\"alif\""));

        var figures = (await kit.SendAsync(Super, HttpMethod.Get, "/saved-reports/figures")).Json!;
        var offered = figures["fields"]!.AsArray().Count + figures["groups"]!.AsArray().Sum(g => g!["figures"]!.AsArray().Count);
        var rows = await LogAsync("concat_ws('|', app, kind, report_key, rows, searched::int)");
        var everything = await TestDatabase.ScalarAsync<string>("select string_agg(r::text, ';') from platform.report_runs r", TestDatabase.OwnerConnection);

        Assert.That(rows.Split(';'), Is.EqualTo(new[]
        {
            $"{App}|list||{Ready.Length}|0",
            $"{App}|view|weekly|{run["totalRows"]}|1",
            $"{App}|detail|class-summary|{opened["totalRows"]}|0",
            $"{App}|figures||{offered}|0",
            $"{App}|ask|preview|{asked["totalRows"]}|1",
            $"{App}|view||0|0",
        }));
        Assert.That(everything, Does.Not.Contain("alif").IgnoreCase.And.Not.Contain("Some Name"));
    }

    [Test]
    public async Task TC_REP_R95_01_the_first_call_of_a_day_removes_app_rows_older_than_12_months()
    {
        await TestDatabase.ExecuteAsync(
            "insert into platform.report_runs (user_id, report_key, version, kind, gender, searched, rows, app, created_at) "
            + "select id, v.key, 1, 'view', 1, false, 0, v.app, now() - v.age from identity.users cross join "
            + "(values ('old-app', 'claude', interval '13 months'), ('new-app', 'claude', interval '11 months'), ('old-own', null, interval '13 months')) v(key, app, age) "
            + $"where token = {Super}");

        await AnswerAsync(Super, "list_reports");

        var left = await TestDatabase.ScalarAsync<string>("select string_agg(report_key, ',' order by report_key) from platform.report_runs where report_key <> ''", TestDatabase.OwnerConnection);
        Assert.That(left, Is.EqualTo("new-app,old-own"));
    }

    [Test]
    public async Task TC_REP_R96_01_the_31st_request_of_a_minute_is_refused_with_the_time_to_wait_and_another_person_is_not()
    {
        for (var i = 0; i < 30; i++)
        {
            Assert.That((await CallAsync(Super, "list_reports", wait: false)).IsError, Is.False, $"call {i + 1}");
        }

        var refused = await CallAsync(Super, "list_reports", wait: false);

        Assert.That((refused.IsError, refused.Text), Is.EqualTo((true, "Too many requests. Try again in 60 seconds.")));
        Assert.That(await CallAsync(Super, "nothing", wait: false), Is.EqualTo(refused), "a tool there is not");
        Assert.That((await CallAsync(GentsAdmin, "list_reports", wait: false)).IsError, Is.False);
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs"), Is.EqualTo(31));
        clock.Now += TimeSpan.FromSeconds(60);
        Assert.That((await CallAsync(Super, "list_reports", wait: false)).IsError, Is.False);
    }

    [Test]
    public async Task TC_REP_R96_01_the_501st_request_of_a_day_is_refused()
    {
        for (var i = 0; i < 500; i++)
        {
            Assert.That((await CallAsync(Super, "list_reports")).IsError, Is.False, $"call {i + 1}");
        }

        Assert.That(await RefusalAsync(Super, "list_reports"), Does.StartWith("Too many requests. Try again in "));
    }

    [Test]
    public async Task A_failure_the_tool_did_not_expect_tells_the_caller_nothing_of_it()
    {
        await TestDatabase.ExecuteAsync("alter table platform.made_reports rename to made_reports_away");
        try
        {
            Assert.That(await RefusalAsync(Super, "list_reports"), Is.EqualTo("Something went wrong. Please try again."));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("alter table platform.made_reports_away rename to made_reports");
        }
    }

    [TestCase("tools/call")]
    [TestCase("tools/list")]
    [TestCase("initialize")]
    public async Task Without_a_connection_nothing_is_answered_and_the_app_learns_where_to_sign_in(string method)
    {
        using var client = connector.CreateClient();

        using var response = await SendAsync(client, method, """{"name":"list_reports","arguments":{}}""");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(response.Headers.WwwAuthenticate.ToString(), Does.Contain("https://api.example.test/.well-known/oauth-protected-resource/mcp"));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("list_reports"));
    }

    [TestCase("disconnected", HttpStatusCode.Unauthorized)]
    [TestCase("role lost", HttpStatusCode.Forbidden)]
    [TestCase("deletion pending", HttpStatusCode.Forbidden)]
    public async Task TC_REP_R86_01_the_next_request_is_refused_once(string change, HttpStatusCode expected)
    {
        await AnswerAsync(GentsAdmin, "list_reports");

        await TestDatabase.ExecuteAsync(change switch
        {
            "disconnected" => "update identity.app_connections set ended_at = now()",
            "role lost" => $"delete from access.user_roles where user_id = (select id from identity.users where token = {GentsAdmin})",
            _ => $"insert into identity.account_deletion_requests (token, status, source, requested_at) values ({GentsAdmin}, 'pending', 'app', now())",
        });

        using var client = await ConnectAsync(GentsAdmin);
        using var response = await SendAsync(client, "tools/call", """{"name":"list_reports","arguments":{}}""");
        Assert.That(response.StatusCode, Is.EqualTo(expected));
        Assert.That(await MembershipTestKit.CountAsync("platform.report_runs"), Is.EqualTo(1));
    }

    [GeneratedRegex("(?<![A-Za-z])(WK-(L-)?[0-9]+|AYD1)")]
    private static partial Regex Codes();

    // The seeded members' numbers: readers and teachers 929101 to 929113, students 900001 and on.
    [GeneratedRegex("(?<![0-9])(9291[0-9]{2}|9000[0-9]{2})(?![0-9])")]
    private static partial Regex MemberNumbers();
}
