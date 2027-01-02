using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqPaste;

// Slice: POST /standard-mcqs/paste {language, level, text, preview, versions} -> {saved, lessons: [{code, topic, subject, name, lesson, questions, change: "new"|"changed"|"same", version, questionsNow, addsLevel}], faults: [{row, fault}]} (MCQT-R15). Contract: spec/api.yaml.
// text is what a spreadsheet puts on the clipboard, columns A to M (domain/PastedRows.cs). The lesson is found by its code without the language letters; its text in the language is replaced by the
// rows (a draft), and the level chosen is added to the lesson. "changed" means the text or the levels would change. A preview saves and locks nothing; a save with any row at fault saves nothing and answers 422 "Row n: ...".
// version is that of the lesson's text in the language (0 for none) and versions {code: version} sends them back: a save after someone else saved one of the lessons is 409 and saves nothing.
// questionsNow is the count of that text (null for none); addsLevel names the level an existing lesson does not have yet, and the save writes it in the history as "level:<name>".
// Order: standard-mcqs:update (401, 403), body (413, 422), language and level (422 "Choose a language" / "Choose a level"), then the rows, at most 500 lessons (422); a save takes the lock 5001 (409) and is one transaction.

internal static class StandardMcqPasteSlice
{
    private const int MaxLessons = 500;

    internal sealed record Input(string? Language, int? Level, string? Text, bool Preview, IReadOnlyDictionary<string, int>? Versions);

    internal sealed record McqPasted(
        string Code, string Topic, string Subject, string Name, string Lesson, int Questions, string Change, int Version, int? QuestionsNow, string? AddsLevel);

    internal sealed record Body(bool Saved, IReadOnlyList<McqPasted> Lessons, IReadOnlyList<PastedRows.RowFault> Faults);

    /// <summary>What every lesson of one paste shares.</summary>
    private sealed record Paste(McqLanguage Language, int Level, bool Save, IReadOnlyDictionary<string, int> Versions, int Token, DateTimeOffset At);

    public static IEndpointRouteBuilder MapStandardMcqPaste(this IEndpointRouteBuilder routes)
    {
        routes.MapPost("/standard-mcqs/paste", HandleAsync).RequireMember(createsMember: true);
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, Permissions permissions, TimeProvider clock, CancellationToken ct)
    {
        var (caller, refusal) = await McqAccess.GuardAsync(context, permissions, ct);
        if (refusal is not null)
        {
            return refusal;
        }

        var (input, bodyRefusal) = await RequestBodies.ReadAsync(context.Request, AssessmentJson.Answers.McqPasteInput, ct);
        if (bodyRefusal is not null)
        {
            return bodyRefusal;
        }

        var language = McqLanguage.Of(input!.Language);
        if (language is null || input.Level is not { } level || !McqLevels.Known(level))
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, language is null ? "Choose a language" : "Choose a level");
        }

        var read = PastedRows.Read(input.Text, language);
        if (read.Lessons.Count > MaxLessons)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, $"A paste can have at most {MaxLessons} lessons. Paste fewer rows at a time.");
        }

        if (!input.Preview && read.Faults.Count > 0)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, $"Row {read.Faults[0].Row}: {read.Faults[0].Fault}");
        }

        var paste = new Paste(language, level, !input.Preview, input.Versions ?? new Dictionary<string, int>(), caller!.Token, clock.GetUtcNow());
        await using var tx = await source.BeginAsync(ct);
        if (paste.Save && !await AssessmentLocks.TryTakeAsync(tx, AssessmentLocks.StandardMcqUpdate, ct))
        {
            return McqStore.Busy();
        }

        var lessons = new List<McqPasted>();
        foreach (var lesson in read.Lessons)
        {
            var pasted = await ApplyAsync(tx, paste, lesson, ct);
            if (pasted is null)
            {
                return McqStore.Stale();
            }

            lessons.Add(pasted);
        }

        // Leaving without a commit, as for a preview or a stale lesson, keeps nothing.
        if (paste.Save)
        {
            await tx.CommitAsync(ct);
        }

        return Results.Json(new Body(paste.Save, lessons, read.Faults), AssessmentJson.Answers.StandardMcqPaste);
    }

    // Null when a save finds another version than the preview answered: someone else has saved the lesson since.
    private static async Task<McqPasted?> ApplyAsync(DbTx tx, Paste paste, PastedRows.Lesson lesson, CancellationToken ct)
    {
        var tail = McqLanguage.TailOf(lesson.Code);
        var set = paste.Save ? await McqStore.LockSetByCodeAsync(tx, tail, ct) : await McqStore.FindSetByCodeAsync(tx, tail, ct);
        var texts = set is null ? [] : await McqStore.TextsAsync(tx, set.Id, ct);
        var before = texts.SingleOrDefault(t => t.Language == paste.Language.Id);
        if (paste.Save && paste.Versions.GetValueOrDefault(lesson.Code) != (before?.Version ?? 0))
        {
            return null;
        }

        // A translation takes its topic and subject from the terms, so that is what is compared and saved.
        var terms = await McqTerms.LoadAsync(tx, paste.Language, ct);
        var text = terms.Apply(lesson.Content, texts.SingleOrDefault(t => t.Language == McqLanguage.English)?.Content);
        var addsLevel = set is not null && !set.Levels.Contains(paste.Level) ? McqLevels.NameOf(paste.Level) : null;
        var same = before is not null && addsLevel is null && before.Content.SameAs(text);
        if (paste.Save && !same)
        {
            await SaveAsync(tx, paste, set, before, lesson with { Content = text }, ct);
        }

        var change = same ? "same" : before is null ? "new" : "changed";
        return new McqPasted(
            lesson.Code, text.Topic!, text.Subject!, text.Name!, text.Lesson!, text.Questions!.Count, change, before?.Version ?? 0, before?.Content.Questions!.Count, addsLevel);
    }

    private static async Task SaveAsync(DbTx tx, Paste paste, McqSet? found, McqStored? before, PastedRows.Lesson lesson, CancellationToken ct)
    {
        var set = found
            ?? await McqStore.InsertSetAsync(tx, McqLanguage.TailOf(lesson.Code), [paste.Level], ct)
            ?? throw new InvalidOperationException("The lesson appeared while the paste held the update lock.");
        if (!set.Levels.Contains(paste.Level))
        {
            await McqStore.AddLevelAsync(tx, set.Id, paste.Level, ct);
            await McqStore.HistoryAsync(tx, set.Id, paste.Language.Id, "level:" + McqLevels.NameOf(paste.Level), null, paste.Token, paste.At, ct);
        }

        await McqStore.SaveDraftAsync(tx, set, paste.Language, before, lesson.Content, paste.Token, paste.At, ct);
    }
}
