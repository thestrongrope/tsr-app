using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>What MCQs are looked up by; all given must hold. The publishing dates go with a class.</summary>
public sealed record McqAsk(
    string? Subject, string? Topic, string? Lesson, string? Level, string? Language, string? Name, string? ClassCode, DateOnly? PublishedFrom, DateOnly? PublishedTo);

/// <summary>
/// A standard MCQ, or with a class one of its own quizzes (<paramref name="Own"/>: a topic and a name only). <paramref name="Published"/> and <paramref name="PublishedOn"/> are of the class asked for;
/// <paramref name="Deactivated"/> is null where the caller does not manage the class's MCQs.
/// </summary>
public sealed record FoundMcq(
    string? Code, string? Topic, string? Subject, string? Lesson, string Name, string? Level, string? Language, bool Own, bool? Published, DateOnly? PublishedOn, bool? Deactivated);

/// <summary>Those found, standard MCQs by level, language and code, or why the lookup is refused.</summary>
public sealed record McqsResult(IReadOnlyList<FoundMcq> Mcqs, string? Refusal);

public sealed partial class ClassLookups
{
    public async Task<McqsResult> FindMcqsAsync(Caller caller, McqAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);

        // The class MCQ page opens with mcqs:manage on an active class; the adherence report shows the classes of the reports reach that have a level.
        var managed = (await _permissions.ClassIdsAsync(caller, "mcqs:manage", ct)).ToHashSet();
        var reach = await ReportScope.KeepAssignedAsync(await ClassReports.ReachedAsync(_db, _permissions, caller, ct), _permissions, caller, ct);
        var reported = (await ReportClasses.ForIdsAsync(_db, reach, ct)).Select(c => c.Id).ToHashSet();
        int[] ids = [.. managed.Union(reported)];
        if (ask.ClassCode is null)
        {
            var standard = await LookupRows.StandardMcqsAsync(_db, ids, [.. reported], ct);
            return new McqsResult([.. standard.Where(m => Fits(m, ask))], null);
        }

        var coded = await ClassReports.CodedAsync(_db, ids, ask.ClassCode, ct);
        if (coded.Count != 1)
        {
            return new McqsResult([], coded.Count == 0 ? ClassReports.NoClass : ClassReports.SharedCode);
        }

        var found = await OfClassAsync(coded[0].Id, managed.Contains(coded[0].Id), reported.Contains(coded[0].Id), ct);
        return new McqsResult([.. found.Where(m => Fits(m, ask))], null);
    }

    // The class's standard MCQs with what each screen says of them, then, for who manages its MCQs, its quizzes that are none of those.
    private async Task<List<FoundMcq>> OfClassAsync(int classId, bool manages, bool reports, CancellationToken ct)
    {
        var standard = await LookupRows.StandardMcqsAsync(_db, [classId], reports ? [classId] : [], ct);
        var quizzes = await LookupRows.QuizzesAsync(_db, classId, ct);
        var copies = quizzes.Where(q => q.McqCode is not null).ToLookup(q => q.McqCode!, StringComparer.OrdinalIgnoreCase);
        List<FoundMcq> found = [.. standard.Select(m => Told(m, [.. copies[m.Code!]], manages, reports))];
        if (!manages)
        {
            return found;
        }

        var listed = standard.Select(m => m.Code!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        found.AddRange(quizzes
            .Where(q => q.McqCode is null || !listed.Contains(q.McqCode))
            .Select(q => Told(new FoundMcq(null, q.Topic, null, null, q.Name, null, null, true, null, null, null), [q], manages, reports: false)));
        return found;
    }

    // The class MCQ page shows every copy, so a deactivated one still says when it was published if there is no other. The adherence report leaves deactivated copies out and says nothing of them.
    private static FoundMcq Told(FoundMcq mcq, IReadOnlyList<LookupRows.Quiz> copies, bool manages, bool reports)
    {
        var live = copies.Where(q => q.DeactivatedAt is null).ToList();
        var shown = manages && live.Count == 0 ? copies : live;
        var on = shown.Max(q => q.PublishedAt);
        return mcq with
        {
            Published = on is not null,
            PublishedOn = on is null ? null : DateOnly.FromDateTime(on.Value.UtcDateTime),
            Deactivated = manages ? copies.Count > 0 && live.Count == 0 : null,
        };
    }

    private static bool Fits(FoundMcq m, McqAsk ask) =>
        Holds(m.Subject, ask.Subject) && Holds(m.Topic, ask.Topic) && Holds(m.Lesson, ask.Lesson) && Holds(m.Level, ask.Level) && Holds(m.Language, ask.Language)
        && Holds(m.Name, ask.Name) && PublishedWithin(m.PublishedOn, ask);

    private static bool PublishedWithin(DateOnly? on, McqAsk ask) =>
        ask is { PublishedFrom: null, PublishedTo: null }
        || (on is not null && on >= (ask.PublishedFrom ?? DateOnly.MinValue) && on <= (ask.PublishedTo ?? DateOnly.MaxValue));
}
