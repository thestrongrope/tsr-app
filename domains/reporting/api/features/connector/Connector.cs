using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

// Slice: POST /mcp -> the Model Context Protocol, stateless, for a member's connected AI app: the tools of ConnectorTools. Contract: capabilities/connector.md.
// identity's middleware (RequireConnection) sets the caller and the app, or refuses the request. The tools that change teams are listed and found only when the connection allows changes and the caller is a super admin now; those of feedback only when it allows feedback and
// the caller may review it now (feedback:review). meeting_report is listed and found only for a caller who holds teams:manage, on any connection.
// Order of a tool call: the caller (refused), the limits (refused, not recorded), the tool (refused, not recorded), reports:read (403),
// the arguments, then what the route of the same report does. A refusal is a tool error with the route's text. Every other call is a row of report_runs.

/// <summary>The day of the last clean-up of old rows by this process.</summary>
internal sealed class ConnectorDay
{
    private int last;

    /// <summary>True once a day.</summary>
    public bool IsNew(DateTimeOffset now)
    {
        var day = DateOnly.FromDateTime(now.UtcDateTime).DayNumber;
        return Interlocked.Exchange(ref last, day) != day;
    }
}

internal static partial class ConnectorSlice
{
    private const string Failed = "Something went wrong. Please try again.";

    private static readonly string[] RecordedFirst = [StudentTools.Name, StudentTools.Record, LookupTools.FindPeople, LookupTools.FindClasses, LookupTools.FindMcqs, ChangeTools.FindTeams, ChangeTools.Propose, ChangeTools.FindFeedback, ChangeTools.ProposeFeedback, ChangeTools.ProposeClasses, MeetingTools.Name];

    private static readonly (string Bucket, int Calls, int Seconds)[] Limits = [("connector-minute", 30, 60), ("connector-day", 500, 86_400)];

    public static IServiceCollection AddConnector(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        // The library logs names and reasons that the AI app sent.
        services.AddLogging(logging => logging.AddFilter("ModelContextProtocol", LogLevel.Error));
        services.TryAddSingleton<ConnectorDay>();
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "tsr-reports", Version = "1" };
                options.ServerInstructions = ConnectorTools.Instructions;
                options.Handlers.ListToolsHandler = ListAsync;
                options.Handlers.CallToolHandler = CallAsync;
            })
            .WithHttpTransport(transport => transport.SessionMode = HttpServerSessionMode.Stateless);
        return services;
    }

    public static IEndpointRouteBuilder MapConnector(this IEndpointRouteBuilder routes)
    {
        routes.MapMcp("/mcp").RequireConnection();
        return routes;
    }

    private static HttpContext Context(IServiceProvider services) => services.GetRequiredService<IHttpContextAccessor>().HttpContext!;

    private static async ValueTask<ListToolsResult> ListAsync(RequestContext<ListToolsRequestParams> request, CancellationToken ct)
    {
        var context = Context(request.Services!);
        var tools = await OfferedAsync(context, context.GetCaller()!, ct);
        return new ListToolsResult { Tools = [.. tools.Select(ConnectorTools.Of)] };
    }

    /// <summary>
    /// What the caller may do through this connection now: change teams, read and answer feedback, change classes, and read the meetings report. Each needs its own right, and each but the report its own consent; the right is asked each time,
    /// so that it stops at once when it is taken away (REP-R182).
    /// </summary>
    private static async Task<(bool Teams, bool Feedback, bool Classes, bool Meetings)> AllowedAsync(HttpContext context, Caller caller, CancellationToken ct)
    {
        var permissions = context.RequestServices.GetRequiredService<Permissions>();
        var teams = context.ConnectionAllowsChanges() && await permissions.IsSuperAdminAsync(caller, ct);
        var feedback = context.ConnectionAllowsFeedback() && await FeedbackChanges.MayAsync(permissions, caller, ct);
        var classes = context.ConnectionAllowsChanges() && await ClassChanges.MayAsync(permissions, caller, ct);
        var meetings = await MeetingReports.MayAsync(permissions, caller, ct);
        return (teams, feedback, classes, meetings);
    }

    private static async Task<IEnumerable<ConnectorTool>> OfferedAsync(HttpContext context, Caller caller, CancellationToken ct)
    {
        var (teams, feedback, classes, meetings) = await AllowedAsync(context, caller, ct);
        return ConnectorTools.For(teams, feedback, classes, meetings, context.RequestServices.GetServices<ConnectorTool>());
    }

    private static async ValueTask<CallToolResult> CallAsync(RequestContext<CallToolRequestParams> request, CancellationToken ct)
    {
        var context = Context(request.Services!);
        try
        {
            return await RunAsync(context, request.Params!.Name, request.Params.Arguments, ct);
        }
        // What was not expected is logged here, and the caller learns nothing of it.
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Tsr.Reporting.Api.Features.Connector"), e);
            return Result(Failed, isError: true);
        }
    }

    private static async Task<CallToolResult> RunAsync(HttpContext context, string name, IDictionary<string, JsonElement>? sent, CancellationToken ct)
    {
        var (caller, app) = (context.GetCaller(), context.GetConnectedApp());
        if (caller is null || app is null)
        {
            return Result("Sign in required", isError: true);
        }

        var services = context.RequestServices;
        if (Wait(services.GetRequiredService<MemberRateLimit>(), caller.Token) is { } seconds)
        {
            return Result(string.Create(CultureInfo.InvariantCulture, $"Too many requests. Try again in {seconds} seconds."), isError: true);
        }

        if ((await OfferedAsync(context, caller, ct)).FirstOrDefault(t => t.Name == name) is not { } tool)
        {
            return Result("Unknown tool: " + ToolArguments.Short(name), isError: true);
        }

        if (services.GetRequiredService<ConnectorDay>().IsNew(services.GetRequiredService<TimeProvider>().GetUtcNow()))
        {
            await PlatformCommands.DeleteOldConnectedRunsAsync(context, ct);
            await ConnectedChanges.DeleteOldAsync(context, services.GetRequiredService<TimeProvider>().GetUtcNow(), ct);
        }

        var call = new ToolCall(context, caller, new ToolArguments(sent), ct);
        var outcome = await OutcomeAsync(tool, call);
        var recorded = await PlatformCommands.RecordReportRunAsync(
            context, new Platform.Api.ReportRun(caller.UserId, outcome.Key, outcome.Version, tool.Kind, outcome.Gender, outcome.Level, outcome.Searched, outcome.Rows, app, outcome.ClassId), ct);
        // What a lookup found, or an answer that names a student, does not leave without the record of it; a report is answered all the same.
        return (RecordedFirst.Contains(tool.Name) || outcome.Named) && !recorded ? Result(Failed, isError: true) : Result(outcome.Text, outcome.IsError);
    }

    private static async Task<ToolOutcome> OutcomeAsync(ConnectorTool tool, ToolCall call)
    {
        if (await ReportsRefusalAsync(call) is { } refused)
        {
            return refused;
        }

        return call.Arguments.Unknown(tool.Arguments) is { } unknown ? ToolOutcome.Refused(unknown) : await tool.RunAsync(call);
    }

    private static async Task<ToolOutcome?> ReportsRefusalAsync(ToolCall call) =>
        await call.Context.RequestServices.GetRequiredService<ClassReports>().MayReadAsync(call.Caller, call.Ct)
            ? null
            : await call.RefuseAsync(ReportOpening.Refused(noAccess: true, invalid: null));

    // The seconds to wait when a limit of the member is reached, else null.
    private static int? Wait(MemberRateLimit limit, int token)
    {
        foreach (var (bucket, calls, seconds) in Limits)
        {
            if (!limit.Allow(bucket, token, calls, seconds))
            {
                return limit.RetryAfterSeconds(bucket, token, seconds);
            }
        }

        return null;
    }

    private static CallToolResult Result(string text, bool isError) => new() { Content = [new TextContentBlock { Text = text }], IsError = isError };

    [LoggerMessage(Level = LogLevel.Error, Message = "A connector tool failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
