using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>
/// The tools that change teams and classes, for super admins, and that answer feedback, for those who may review it (ConnectorSlice lists them to nobody else). A proposal is the change made by the owning domain's command
/// (access, classes, or platform for feedback) and undone; making it makes it again and commits only when it says the same lines, within ten minutes. The record of a made change is the proposal's own
/// row (platform), in the same transaction.
/// </summary>
internal static partial class ChangeTools
{
    public const string FindTeams = "find_teams";
    public const string Propose = "propose_team_changes";
    public const string Make = "make_change";
    public const string FindFeedback = "find_feedback";
    public const string ProposeFeedback = "propose_feedback_changes";
    public const string MakeFeedback = "make_feedback_change";
    public const string ProposeClasses = "propose_class_changes";
    public const string MakeClass = "make_class_change";

    private const string NoNotice = "No notice is sent.";
    private const string Nul = "A value must not hold a NUL character";
    private const string Nothing = "Nothing would change.";
    private const string NoSuch = "There is no such proposal";
    private const string AlreadyMade = "This change has already been made";
    private const string Over = "This proposal is over: propose the change again";
    private const string BadNumber = "The argument proposal must be the number of a proposal";
    private const string Savepoint = "proposal";

    private static readonly TimeSpan Life = TimeSpan.FromMinutes(10);

    // What is said of each kind of change, which only its own make tool makes.
    private sealed record Kind(string Next, string Fresh, string NotConfirmed);

    private static readonly Kind Teams = new("Show these lines to the person and call make_change only after their yes.", "The teams have changed or the proposal is older than ten minutes: nothing was made.", string.Empty);
    private static readonly Kind Feedback = Confirmable(MakeFeedback, ProposeFeedback, "feedback has");
    private static readonly Kind Classes = Confirmable(MakeClass, ProposeClasses, "classes have");

    private static Kind Confirmable(string make, string propose, string subject) => new(
        $"Show these lines to the person and call {make}, with the proposal number and confirm, only after their yes.",
        $"The {subject} changed or the proposal is older than ten minutes: nothing was made.",
        $"The argument confirm must be exactly the text {propose} answered: nothing was made.");

    private static Kind KindOf(string action) =>
        FeedbackChanges.Actions.Contains(action) ? Feedback : ClassChanges.Actions.Contains(action) ? Classes : Teams;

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

        var (json, rows) = await FeedbackChanges.ListAsync(Db(call), state == "all" ? null : state == "closed", member, offset, call.Ct);
        return new ToolOutcome(json, false, Rows: rows);
    }

    public static Task<ToolOutcome> ProposeTeamsAsync(ToolCall call) => ProposeAsync(call, TeamChanges.Actions);

    public static Task<ToolOutcome> ProposeFeedbackAsync(ToolCall call) => ProposeAsync(call, FeedbackChanges.Actions);

    public static Task<ToolOutcome> ProposeClassesAsync(ToolCall call) => ProposeAsync(call, ClassChanges.Actions);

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

        // The database holds no NUL, and what it says of one quotes the value.
        if (EscapedNul().IsMatch(sent.GetRawText()))
        {
            return ToolOutcome.Refused(Nul);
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
            return Answered(new ProposalAnswer(null, null, null, [], Nothing, null, null), 0);
        }

        var number = await AddAsync(tx, call, action, changes, result.Lines);
        await tx.CommitAsync(call.Ct);
        return Answered(
            new ProposalAnswer(null, null, number, Texts(result.Lines), Notice(result), Confirm(result.Lines), KindOf(action).Next),
            result.Lines.Count);
    }

    public static Task<ToolOutcome> MakeAsync(ToolCall call) => MakeAsync(call, Teams, confirm: null);

    public static Task<ToolOutcome> MakeFeedbackAsync(ToolCall call) => MakeAsync(call, Feedback, call.Arguments.Required("confirm"));

    public static Task<ToolOutcome> MakeClassAsync(ToolCall call) => MakeAsync(call, Classes, call.Arguments.Required("confirm"));

    // Each tool is offered only to who may make what it makes (ConnectorSlice), and makes no proposal of another kind.
    private static async Task<ToolOutcome> MakeAsync(ToolCall call, Kind kind, string? confirm)
    {
        var number = call.Arguments.Whole("proposal", BadNumber, 1);
        if (call.Arguments.Refusal is not null || number is not { } id)
        {
            return ToolOutcome.Refused(call.Arguments.Refusal ?? BadNumber);
        }

        await using var tx = await Db(call).BeginAsync(call.Ct);
        await ConnectedChanges.HoldAsync(tx, call.Ct);
        var proposal = await ConnectedChanges.LockAsync(tx, id, call.Caller.UserId, call.Context.GetConnectedApp()!, call.Ct);
        if (proposal is not null && KindOf(proposal.Action) != kind)
        {
            proposal = null;
        }

        if (proposal is null || proposal.Made || proposal.Replaced)
        {
            return ToolOutcome.Refused(proposal is null ? NoSuch : proposal.Made ? AlreadyMade : Over);
        }

        return await MadeAsync(tx, call, id, proposal, confirm);
    }

    // The proposal is locked. What was run is undone unless it is exactly what was shown, and confirmed in its words; a wrong confirm leaves the proposal standing.
    private static async Task<ToolOutcome> MadeAsync(DbTx tx, ToolCall call, int id, StoredChange proposal, string? confirm)
    {
        var clock = Clock(call);
        var now = clock.GetUtcNow();
        using var changes = JsonDocument.Parse(proposal.Changes);
        var kind = KindOf(proposal.Action);
        if (kind == Feedback && !FeedbackChanges.TakeTurns(call.Context.RequestServices.GetRequiredService<MemberRateLimit>(), call.Caller.UserId, changes.RootElement.GetArrayLength()))
        {
            return ToolOutcome.Refused(FeedbackChanges.Throttled);
        }

        var result = await TriedAsync(tx, call, proposal.Action, changes.RootElement);
        if (result.Refusal is null && now - proposal.ProposedAt <= Life
            && await ConnectedChanges.TryMakeAsync(tx, id, Json(result.Lines), now, call.Ct))
        {
            if (confirm != Confirm(result.Lines))
            {
                return ToolOutcome.Refused(kind.NotConfirmed);
            }

            // The screens' limit on opening the same class twice, asked only now that it would be committed; refused, the transaction is dropped and the proposal stands.
            if (kind == Classes
                && await ClassChanges.TakeTurnsAsync(tx, call.Context.RequestServices.GetRequiredService<MemberRateLimit>(), proposal.Action, changes.RootElement, call.Ct) is { } noTurn)
            {
                return ToolOutcome.Refused(noTurn);
            }

            await tx.CommitAsync(call.Ct);
            return Answered(new ProposalAnswer(true, null, null, Texts(result.Lines), Notice(result), null, null), result.Lines.Count);
        }

        await tx.ExecuteAsync($"rollback to savepoint proposal", call.Ct);
        await ConnectedChanges.ReplaceAsync(tx, id, now, call.Ct);
        int? fresh = result.Refusal is null && result.Lines.Count > 0 ? await AddAsync(tx, call, proposal.Action, proposal.Changes, result.Lines) : null;
        await tx.CommitAsync(call.Ct);
        return result.Refusal is { } refusal
            ? ToolOutcome.Refused(refusal)
            : Answered(
                new ProposalAnswer(
                    false, kind.Fresh, fresh, Texts(result.Lines), fresh is null ? Nothing : Notice(result),
                    fresh is null ? null : Confirm(result.Lines), fresh is null ? null : kind.Next),
                result.Lines.Count);
    }

    private static async Task<ChangeResult> TriedAsync(DbTx tx, ToolCall call, string action, JsonElement changes)
    {
        await tx.ExecuteAsync($"savepoint proposal", call.Ct);
        if (FeedbackChanges.Actions.Contains(action))
        {
            var notices = call.Context.RequestServices.GetRequiredService<IFeedbackNotice>();
            return await FeedbackChanges.PreviewOrMakeAsync(tx, Clock(call), notices, call.Caller, action, changes, call.Ct);
        }

        if (ClassChanges.Actions.Contains(action))
        {
            return await ClassChanges.PreviewOrMakeAsync(tx, Clock(call), call.Caller, action, changes, call.Ct);
        }

        TeamChangeAsk[] asked = [.. changes.EnumerateArray().Select(c => new TeamChangeAsk(action, c))];
        return await TeamChanges.PreviewOrMakeAsync(tx, Clock(call), call.Caller, asked, call.Ct);
    }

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

    // What make_feedback_change and make_class_change must be given: a line for each change that has one, which those of teams do not.
    private static string? Confirm(IReadOnlyList<ChangeLine> lines) =>
        lines.Any(l => l.Confirm is not null) ? string.Join('\n', lines.Select(l => l.Confirm)) : null;

    // The escape of a NUL, in a name or a value: a backslash that is not itself escaped, then u0000.
    [GeneratedRegex(@"(?<!\\)(?:\\\\)*\\u0000")]
    private static partial Regex EscapedNul();

    private static string[] Texts(IReadOnlyList<ChangeLine> lines) => [.. lines.Select(l => l.Text)];

    private static ToolOutcome Answered(ProposalAnswer answer, int rows) =>
        new(JsonSerializer.Serialize(answer, ReportingJson.Answers.ProposalAnswer), false, Rows: rows);

    private static NpgsqlDataSource Db(ToolCall call) => call.Context.RequestServices.GetRequiredService<NpgsqlDataSource>();

    private static TimeProvider Clock(ToolCall call) => call.Context.RequestServices.GetRequiredService<TimeProvider>();
}
