using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Access.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The tool of the meetings report (issue 200, TEAM R83), for those who hold teams:manage. It answers what the routes of the app answer, from access's one read (<see cref="MeetingReports"/>):
/// never minutes, agenda, place or link.
/// </summary>
internal static class MeetingTools
{
    public const string Name = "meeting_report";

    private static readonly string[] States = ["overdue", "on_time", "waiting", "not_set"];

    public static async Task<ToolOutcome> RunAsync(ToolCall call)
    {
        var team = call.Arguments.Whole("team_id", "The argument team_id must be the number of a team", 1);
        var group = call.Arguments.Whole("group_id", "The argument group_id must be the number of a group", 1);
        var gender = call.Arguments.Whole("gender", "The argument gender must be 1 (gents) or 2 (ladies)", 1, 2);
        var state = call.Arguments.Text("state");
        if (state is not null && !States.Contains(state))
        {
            call.Arguments.Refuse("The argument state must be overdue, on_time, waiting or not_set");
        }

        if (team is not null && group is not null)
        {
            call.Arguments.Refuse("Give team_id or group_id, not both");
        }

        var one = team ?? group;
        if (one is not null && (state ?? gender?.ToString(System.Globalization.CultureInfo.InvariantCulture)) is not null)
        {
            call.Arguments.Refuse("state and gender narrow the whole report: leave them out for one team or group");
        }

        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var services = call.Context.RequestServices;
        var (source, permissions, clock) = (services.GetRequiredService<NpgsqlDataSource>(), services.GetRequiredService<Permissions>(), services.GetRequiredService<TimeProvider>());
        var found = one is int id
            ? await MeetingReports.ReportOfAsync(source, permissions, clock, call.Caller, group is not null, id, call.Ct)
            : await MeetingReports.ReportAsync(source, permissions, clock, call.Caller, gender, state, call.Ct);
        // Without an id the report is refused only to who may not have the tool.
        return found is { } answer
            ? new ToolOutcome(answer.Json, false, Rows: answer.Rows)
            : ToolOutcome.Refused(group is not null ? "Group not found" : team is not null ? "Team not found" : "You do not have permission to do that");
    }
}
