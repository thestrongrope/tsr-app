using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Tsr.Classes.Api;
using Tsr.Platform.Api;
using Tsr.Reporting.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Features.Connector;

/// <summary>The tools of saved and latest questions. ConnectorSlice has checked the limits, the access and the argument names before.</summary>
internal static class SavedTools
{
    private const string OwnNote = "Your own saved question";
    private const string CommonNote = "A common saved question";
    private const string Number = "The argument question must be a number from ask or latest_questions";

    // What save_question takes in place of a question's number; days goes with either.
    private static readonly string[] OwnQuestion = ["columns", "conditions", "groupBy", "orderBy", "descending", "gender", "level", "country", "city", "search", "from", "to"];

    public static async Task<ToolOutcome> LatestAsync(ToolCall call)
    {
        var count = call.Arguments.Whole("count", SavedQuestions.BadCount, 1, SavedQuestions.MostShown) ?? SavedQuestions.LatestShown;
        var key = call.Arguments.Text("key");
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var reports = call.Context.RequestServices.GetRequiredService<ClassReports>();
        if (key is not null)
        {
            var runs = await ReportRuns.OfAsync(Db(call), reports, call.Caller, key, count, forTool: true, call.Ct);
            return runs is null
                ? await call.RefuseAsync(ReportOpening.UnknownReport())
                : new ToolOutcome(JsonSerializer.Serialize(runs, ReportingJson.Answers.RunsAnswer), false, Rows: runs.Runs.Count);
        }

        var latest = await ReportRuns.LatestAsync(Db(call), reports, call.Caller, count, call.Ct);
        return new ToolOutcome(JsonSerializer.Serialize(new LatestAnswer(latest), ReportingJson.Answers.LatestAnswer), false, Rows: latest.Count);
    }

    public static async Task<ToolOutcome> SaveAsync(ToolCall call)
    {
        var (sentName, sentTitle) = (call.Arguments.Required("shortName"), call.Arguments.Text("title"));
        var number = call.Arguments.Whole("question", Number, 1);
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        var (name, badName) = SavedQuestions.ShortNameOf(sentName);
        if (name is null)
        {
            return ToolOutcome.Refused(badName!);
        }

        var (made, instead) = number is { } asked ? await AskedAsync(call, asked, name, sentTitle) : await OwnAsync(call);
        if (made is null)
        {
            return instead!;
        }

        var title = sentTitle?.Trim() ?? SavedQuestions.TitleOf(made);
        if (SavedQuestions.TitleRefusal(title) is { } badTitle)
        {
            return ToolOutcome.Refused(badTitle);
        }

        var (key, notSaved) = await SavedQuestions.SaveAsync(Db(call), call.Caller.UserId, title, made, name, call.Context.GetConnectedApp(), call.Ct);
        return key is null
            ? ToolOutcome.Refused(notSaved!)
            : new ToolOutcome(JsonSerializer.Serialize(new KeptAnswer(key, name, title, "Saved. Only you see it."), ReportingJson.Answers.KeptAnswer), false, key, 1);
    }

    public static async Task<ToolOutcome> RunAsync(ToolCall call)
    {
        var name = call.Arguments.Text("name");
        var number = call.Arguments.Whole("question", Number, 1);
        var (sent, offset) = (call.Arguments.Filters(), call.Arguments.Offset());
        if (call.Arguments.Refusal is { } bad)
        {
            return ToolOutcome.Refused(bad);
        }

        if ((name is null) == (number is null))
        {
            return ToolOutcome.Refused("Give name or question, one of them");
        }

        return name is null ? await RunAskedAsync(call, number!.Value, sent, offset) : await RunNamedAsync(call, name.Trim(), sent, offset);
    }

    // Their own first, a report or a question about a student, then a common report.
    private static async Task<ToolOutcome> RunNamedAsync(ToolCall call, string name, ReportFilters filters, int offset)
    {
        var all = await MadeReports.ListAsync(Db(call), call.Caller.UserId, call.Ct);
        var questions = await MadeReports.ListNamedQuestionsAsync(Db(call), call.Caller.UserId, call.Ct);
        var named = all.Where(r => Is(r.ShortName, name)).ToList();
        var own = named.FirstOrDefault(r => r.MakerId == call.Caller.UserId);
        var common = named.FirstOrDefault(r => r.Shared);
        var question = questions.FirstOrDefault(q => Is(q.ShortName, name));
        if (question is null && own is null && common is null)
        {
            return ToolOutcome.Refused(NoSuchName(name, [.. all.Select(r => r.ShortName), .. questions.Select(q => q.ShortName)]));
        }

        var ownNote = common is not null && common.Id != own?.Id ? OwnNote + "; a common one has the same short name" : OwnNote;
        if (question is not null)
        {
            return await StudentTools.RunKeptAsync(call, question, StudentQuestion.Parse(question.Definition)!, filters, offset, ownNote);
        }

        return await AnswerAsync(call, ReportFinder.KeyOf((own ?? common)!.Id), filters, offset, own is null ? CommonNote : ownNote);
    }

    private static bool Is(string? shortName, string name) => string.Equals(shortName, name, StringComparison.OrdinalIgnoreCase);

    // The reader's own names and the common ones: neither list holds another person's private one.
    private static string NoSuchName(string name, IReadOnlyList<string?> shortNames)
    {
        var names = shortNames.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var there = names.Count == 0 ? "None is saved yet." : "The names there are: " + string.Join(", ", names);
        return $"There is no saved question {ToolArguments.Short(name)}. {there}";
    }

    private static async Task<ToolOutcome> RunAskedAsync(ToolCall call, int number, ReportFilters sent, int offset)
    {
        if (await MadeReports.FindQuestionAsync(Db(call), number, call.Caller.UserId, call.Ct) is not { } question)
        {
            return ToolOutcome.Refused(SavedQuestions.Unknown);
        }

        if (StudentQuestion.Parse(question.Definition) is { } student)
        {
            return await StudentTools.RunKeptAsync(call, question, student, sent, offset, note: null);
        }

        // Dates given take the place of the kept ones, both together.
        var (from, to) = (sent.From ?? sent.To) is null ? (question.From, question.To) : (sent.From, sent.To);
        var filters = sent with { From = from, To = to, Search = question.Search };
        return await AnswerAsync(call, ReportFinder.AskedKeyOf(number), filters, offset, note: null);
    }

    private static async Task<ToolOutcome> AnswerAsync(ToolCall call, string key, ReportFilters filters, int offset, string? note)
    {
        var (definition, saved, unknown) = await ReportFinder.FindAsync(Db(call), call.Caller, key, call.Ct);
        if (definition is null)
        {
            return await call.RefuseAsync(unknown!);
        }

        var (report, refusal) = await ReadingTools.OpenAsync(call, definition, filters);
        if (report is null)
        {
            return refusal!;
        }

        if (offset == 0)
        {
            await ReportOpening.KeepRunAsync(call.Context, call.Caller, key, report, filters, call.Ct);
        }

        // A made report names its maker to the app's readers; an AI app is not told who.
        var description = saved is null || saved.MakerId == call.Caller.UserId ? definition.Description : ReportShelves.SharedByStaff;
        return ReadingTools.OutcomeOf(report, ReadingTools.AnswerOf(report, definition.Title, description, offset) with { Key = key, Saved = note });
    }

    private static async Task<ToolOutcome> NameStudentAsync(ToolCall call, int number, StudentQuestion student, string name, string? title, int? days)
    {
        if (title is not null)
        {
            return ToolOutcome.Refused("A saved question about a student has no title: give shortName only");
        }

        var result = await MadeReports.NameQuestionAsync(Db(call), number, call.Caller.UserId, name, days, call.Ct);
        if (result != MadeReportSaving.Saved)
        {
            return ToolOutcome.Refused(result == MadeReportSaving.NameTaken ? SavedQuestions.WhyNot(result, name) : SavedQuestions.Unknown);
        }

        var answer = new KeptAnswer(ReportFinder.AskedKeyOf(number), name, SavedQuestions.StudentTitle(student.Student, code: null), "Saved. Only you see it.");
        return new ToolOutcome(JsonSerializer.Serialize(answer, ReportingJson.Answers.KeptAnswer), false, Rows: 1);
    }

    // A question asked before, by its number, as it is saved.
    private static async Task<(MadeReport? Made, ToolOutcome? Instead)> AskedAsync(ToolCall call, int number, string name, string? title)
    {
        if (OwnQuestion.Any(a => call.Arguments.Value(a).ValueKind != JsonValueKind.Undefined))
        {
            return (null, ToolOutcome.Refused("Give question, or what to ask, not both"));
        }

        var days = call.Arguments.Whole("days", SavedQuestions.BadDays);
        if (call.Arguments.Refusal is not null || (days is { } given && !MadeReport.Periods.Contains(given)))
        {
            return (null, ToolOutcome.Refused(SavedQuestions.BadDays));
        }

        if (await MadeReports.FindQuestionAsync(Db(call), number, call.Caller.UserId, call.Ct) is not { } question)
        {
            return (null, ToolOutcome.Refused(SavedQuestions.Unknown));
        }

        // A question about a student is named where it is kept, so that it can never be shared.
        if (StudentQuestion.Parse(question.Definition) is { } student)
        {
            return (null, await NameStudentAsync(call, question.Id, student, name, title, days));
        }

        var (made, refused) = SavedQuestions.ToSave(question, days);
        return made is null ? (null, ToolOutcome.Refused(refused!)) : (made, null);
    }

    // What ask would answer, as it is saved: it is run once, so that a place no class has is refused by name.
    private static async Task<(MadeReport? Made, ToolOutcome? Refusal)> OwnAsync(ToolCall call)
    {
        var filters = call.Arguments.Filters();
        if (filters.Search is not null)
        {
            return (null, ToolOutcome.Refused(SavedQuestions.NoSearch));
        }

        if ((filters.From ?? filters.To) is not null)
        {
            return (null, ToolOutcome.Refused("A saved question has a period of days, not dates: give days in place of from and to"));
        }

        var (made, bad) = ReadingTools.QuestionOf(call, filters);
        if (made is null)
        {
            return (null, ToolOutcome.Refused(bad!));
        }

        var (report, refusal) = await ReadingTools.OpenAsync(call, ReadingTools.PreviewOf(made), filters, asked: made);
        if (report is null)
        {
            return (null, refusal);
        }

        var (narrowed, tooMany) = ReadingTools.Narrowed(made, report.By);
        return narrowed is null ? (null, ToolOutcome.Refused(tooMany!)) : (narrowed, null);
    }

    private static NpgsqlDataSource Db(ToolCall call) => call.Context.RequestServices.GetRequiredService<NpgsqlDataSource>();
}
