using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Access.Api;
using Tsr.Assessment.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Assessment.Api.Features.StandardMcqPaste;

// Slice: POST /standard-mcqs/paste {language, level, text, preview} -> {saved, lessons: [{code, topic, subject, name, lesson, questions, change: "new"|"changed"|"same"}], faults: [{row, fault}]} (MCQT-R15). Contract: spec/api.yaml.
// text is what a spreadsheet puts on the clipboard, columns A to M (domain/PastedRows.cs). The lesson is found by its code without the language letters; its text in the language is replaced by the
// rows (a draft), and the level chosen is added to the lesson. "changed" means the text or the levels would change. A preview saves nothing; a save with any row at fault saves nothing and answers 422 "Row n: ...".
// Order: standard-mcqs:update (401, 403), body (413, 422), language and level (422 "Choose a language" / "Choose a level"), then the rows; a save takes the lock 5001 (409) and is one transaction.

internal static class StandardMcqPasteSlice
{
    internal sealed record Input(string? Language, int? Level, string? Text, bool Preview);

    internal sealed record McqPasted(string Code, string Topic, string Subject, string Name, string Lesson, int Questions, string Change);

    internal sealed record Body(bool Saved, IReadOnlyList<McqPasted> Lessons, IReadOnlyList<PastedRows.RowFault> Faults);

    /// <summary>What every lesson of one paste shares.</summary>
    private sealed record Paste(McqLanguage Language, int Level, bool Save, int Token, DateTimeOffset At);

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
        if (!input.Preview && read.Faults.Count > 0)
        {
            return Problem.Detail(StatusCodes.Status422UnprocessableEntity, $"Row {read.Faults[0].Row}: {read.Faults[0].Fault}");
        }

        var paste = new Paste(language, level, !input.Preview, caller!.Token, clock.GetUtcNow());
        await using var tx = await source.BeginAsync(ct);
        if (paste.Save && !await AssessmentLocks.TryTakeAsync(tx, AssessmentLocks.StandardMcqUpdate, ct))
        {
            return McqStore.Busy();
        }

        var lessons = new List<McqPasted>();
        foreach (var lesson in read.Lessons)
        {
            var change = await ApplyAsync(tx, paste, lesson, ct);
            var text = lesson.Content;
            lessons.Add(new McqPasted(lesson.Code, text.Topic!, text.Subject!, text.Name!, text.Lesson!, text.Questions!.Count, change));
        }

        // A preview writes nothing; leaving without a commit also releases the rows it locked.
        if (paste.Save)
        {
            await tx.CommitAsync(ct);
        }

        return Results.Json(new Body(paste.Save, lessons, read.Faults), AssessmentJson.Answers.StandardMcqPaste);
    }

    private static async Task<string> ApplyAsync(DbTx tx, Paste paste, PastedRows.Lesson lesson, CancellationToken ct)
    {
        var tail = McqLanguage.TailOf(lesson.Code);
        var set = await McqStore.LockSetByCodeAsync(tx, tail, ct);
        var before = set is null ? null : (await McqStore.TextsAsync(tx, set.Id, ct)).SingleOrDefault(t => t.Language == paste.Language.Id);
        var newLevel = set is not null && !set.Levels.Contains(paste.Level);
        if (before is not null && !newLevel && before.Content.SameAs(lesson.Content))
        {
            return "same";
        }

        if (paste.Save)
        {
            set ??= await McqStore.InsertSetAsync(tx, tail, [paste.Level], ct)
                ?? throw new InvalidOperationException("The lesson appeared while the paste held the update lock.");
            if (newLevel)
            {
                await McqStore.AddLevelAsync(tx, set.Id, paste.Level, ct);
            }

            await McqStore.SaveDraftAsync(tx, set, paste.Language, before, lesson.Content, paste.Token, paste.At, ct);
        }

        return before is null ? "new" : "changed";
    }
}
