using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The tools that change teams and answer feedback, for super admins (ConnectorSlice lists them to nobody else). A proposal is the change made by the owning domain's command (access,
/// or platform for feedback) and undone; making it makes it again and commits only when it says the same lines, within ten minutes. The record of a made change is the proposal's own
/// row (platform), in the same transaction.
/// </summary>
internal static class ChangeTools
{
    public const string FindTeams = "find_teams";
    public const string Propose = "propose_team_changes";
    public const string Make = "make_change";
    public const string FindFeedback = "find_feedback";
    public const string ProposeFeedback = "propose_feedback_changes";

    private const string NoNotice = "No notice is sent.";
    private const string Next = "Show these lines to the person and call make_change only after their yes.";
    private const string FreshTeams = "The teams have changed or the proposal is older than ten minutes: nothing was made.";
    private const string FreshFeedback = "The feedback has changed or the proposal is older than ten minutes: nothing was made.";
    private const string Nothing = "Nothing would change.";
    private const string NoSuch = "There is no such proposal";
    private const string AlreadyMade = "This change has already been made";
    private const string Over = "This proposal is over: propose the change again";
    private const string BadNumber = "The argument proposal must be the number propose_team_changes gave";
    private const string Savepoint = "proposal";

    private static readonly TimeSpan Life = TimeSpan.FromMinutes(10);

    public static async Task<ToolOutcome> FindAsync(ToolCall call)
    {
        var name = call.Arguments.Text("name");
        var gender = call.Arguments.Whole("gender", "The argument gender must be 1 (gents) or 2 (ladies)", 1, 2);
        var member = call.Arguments.Whole("number", "The argument number must be a member number", 1);
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        await using var tx = await Db(call).BeginAsync(call.Ct);
        return await TeamChanges.ListAsync(tx, call.Caller, name, gender, member, call.Ct) is { } found
            ? new ToolOutcome(found.Json, false, Rows: found.Rows)
            : ToolOutcome.Refused("You do not have permission to do that");
    }

    public static async Task<ToolOutcome> FindFeedbackAsync(ToolCall call)
    {
        var state = call.Arguments.Text("state") ?? "open";
        var member = call.Arguments.Whole("number", "The argument number must be a member number", 1);
        var offset = call.Arguments.Offset();
        if (state is not ("open" or "closed" or "all"))
        {
            call.Arguments.Refuse("The argument state must be open, closed or all");
        }

        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        if (!await MayAnswerFeedbackAsync(call))
        {
            return ToolOutcome.Refused("You do not have permission to do that");
        }

        var (json, rows) = await FeedbackChanges.ListAsync(Db(call), state == "all" ? null : state == "closed", member, offset, call.Ct);
        return new ToolOutcome(json, false, Rows: rows);
    }

    public static Task<ToolOutcome> ProposeTeamsAsync(ToolCall call) => ProposeAsync(call, TeamChanges.Actions);

    public static async Task<ToolOutcome> ProposeFeedbackAsync(ToolCall call) =>
        await MayAnswerFeedbackAsync(call) ? await ProposeAsync(call, FeedbackChanges.Actions) : ToolOutcome.Refused("You do not have permission to do that");

    private static async Task<ToolOutcome> ProposeAsync(ToolCall call, IReadOnlyList<string> actions)
    {
        var action = call.Arguments.Required("action");
        var sent = call.Arguments.Value("changes");
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        if (!actions.Contains(action))
        {
            return ToolOutcome.Refused("The argument action must be one of " + string.Join(", ", actions));
        }

        if (sent.ValueKind != JsonValueKind.Array)
        {
            return ToolOutcome.Refused("The argument changes must be a list of changes");
        }

        await using var tx = await Db(call).BeginAsync(call.Ct);
        await ConnectedChanges.HoldAsync(tx, call.Ct);
        var changes = sent.GetRawText();
        var result = await TriedAsync(tx, call, action, sent);
        if (result.Refusal is { } refusal)
        {
            var count = sent.GetArrayLength();
            return ToolOutcome.Refused(count > 1 && result.Failed > 0
                ? string.Create(CultureInfo.InvariantCulture, $"Change {result.Failed} of {count}: {refusal}")
                : refusal);
        }

        await tx.ExecuteAsync($"rollback to savepoint proposal", call.Ct);
        if (result.Lines.Count == 0)
        {
            return Answered(new ProposalAnswer(null, null, null, [], Nothing, null), 0);
        }

        var number = await AddAsync(tx, call, action, changes, result.Lines);
        await tx.CommitAsync(call.Ct);
        return Answered(new ProposalAnswer(null, null, number, Texts(result.Lines), Notice(result), Next), result.Lines.Count);
    }

    public static async Task<ToolOutcome> MakeAsync(ToolCall call)
    {
        var number = call.Arguments.Whole("proposal", BadNumber, 1);
        if (call.Arguments.Refusal is not null || number is not { } id)
        {
            return ToolOutcome.Refused(BadNumber);
        }

        // Asked before the transaction, so that one connection is held at a time.
        var answersFeedback = call.Context.ConnectionAllowsFeedback() && await MayAnswerFeedbackAsync(call);
        await using var tx = await Db(call).BeginAsync(call.Ct);
        await ConnectedChanges.HoldAsync(tx, call.Ct);
        var proposal = await ConnectedChanges.LockAsync(tx, id, call.Caller.UserId, call.Context.GetConnectedApp()!, call.Ct);
        // A proposal belongs to a person and an app: another connection of theirs may not have been allowed feedback.
        if (proposal is not null && FeedbackChanges.Actions.Contains(proposal.Action) && !answersFeedback)
        {
            proposal = null;
        }

        if (proposal is null || proposal.Made || proposal.Replaced)
        {
            return ToolOutcome.Refused(proposal is null ? NoSuch : proposal.Made ? AlreadyMade : Over);
        }

        return await MadeAsync(tx, call, id, proposal);
    }

    // The proposal is locked. What was run is undone unless it is exactly what was shown.
    private static async Task<ToolOutcome> MadeAsync(DbTx tx, ToolCall call, int id, StoredChange proposal)
    {
        var clock = Clock(call);
        var now = clock.GetUtcNow();
        using var changes = JsonDocument.Parse(proposal.Changes);
        var feedback = FeedbackChanges.Actions.Contains(proposal.Action);
        if (feedback && !FeedbackChanges.TakeTurns(call.Context.RequestServices.GetRequiredService<MemberRateLimit>(), call.Caller.UserId, changes.RootElement.GetArrayLength()))
        {
            return ToolOutcome.Refused(FeedbackChanges.Throttled);
        }

        var result = await TriedAsync(tx, call, proposal.Action, changes.RootElement);
        if (result.Refusal is null && now - proposal.ProposedAt <= Life
            && await ConnectedChanges.TryMakeAsync(tx, id, Json(result.Lines), now, call.Ct))
        {
            await tx.CommitAsync(call.Ct);
            return Answered(new ProposalAnswer(true, null, null, Texts(result.Lines), Notice(result), null), result.Lines.Count);
        }

        await tx.ExecuteAsync($"rollback to savepoint proposal", call.Ct);
        await ConnectedChanges.ReplaceAsync(tx, id, now, call.Ct);
        int? fresh = result.Refusal is null && result.Lines.Count > 0 ? await AddAsync(tx, call, proposal.Action, proposal.Changes, result.Lines) : null;
        await tx.CommitAsync(call.Ct);
        return result.Refusal is { } refusal
            ? ToolOutcome.Refused(refusal)
            : Answered(
                new ProposalAnswer(false, feedback ? FreshFeedback : FreshTeams, fresh, Texts(result.Lines), fresh is null ? Nothing : Notice(result), fresh is null ? null : Next), result.Lines.Count);
    }

    private static async Task<ChangeResult> TriedAsync(DbTx tx, ToolCall call, string action, JsonElement changes)
    {
        await tx.ExecuteAsync($"savepoint proposal", call.Ct);
        if (FeedbackChanges.Actions.Contains(action))
        {
            var notices = call.Context.RequestServices.GetRequiredService<IFeedbackNotice>();
            return await FeedbackChanges.PreviewOrMakeAsync(tx, Clock(call), notices, call.Caller, action, changes, call.Ct);
        }

        TeamChangeAsk[] asked = [.. changes.EnumerateArray().Select(c => new TeamChangeAsk(action, c))];
        return await TeamChanges.PreviewOrMakeAsync(tx, Clock(call), call.Caller, asked, call.Ct);
    }

    private static Task<bool> MayAnswerFeedbackAsync(ToolCall call) =>
        FeedbackChanges.MayAsync(call.Context.RequestServices.GetRequiredService<Permissions>(), call.Caller, call.Ct);

    // Said of what would be sent, or was: a change of teams sends nothing.
    private static string Notice(ChangeResult result) => result.Messages switch
    {
        0 => NoNotice,
        1 => "1 message is sent.",
        _ => string.Create(CultureInfo.InvariantCulture, $"{result.Messages} messages are sent."),
    };

    private static Task<int> AddAsync(DbTx tx, ToolCall call, string action, string changes, IReadOnlyList<ChangeLine> lines) =>
        ConnectedChanges.AddAsync(
            tx, new ProposedChange(call.Caller.UserId, call.Context.GetConnectedApp()!, action, changes, Json(lines)), Clock(call).GetUtcNow(), call.Ct);

    private static string Json(IReadOnlyList<ChangeLine> lines) => JsonSerializer.Serialize(lines, ReportingJson.Answers.IReadOnlyListChangeLine);

    private static string[] Texts(IReadOnlyList<ChangeLine> lines) => [.. lines.Select(l => l.Text)];

    private static ToolOutcome Answered(ProposalAnswer answer, int rows) =>
        new(JsonSerializer.Serialize(answer, ReportingJson.Answers.ProposalAnswer), false, Rows: rows);

    private static NpgsqlDataSource Db(ToolCall call) => call.Context.RequestServices.GetRequiredService<NpgsqlDataSource>();

    private static TimeProvider Clock(ToolCall call) => call.Context.RequestServices.GetRequiredService<TimeProvider>();
}
