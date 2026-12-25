using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>One standard MCQ of one class. <paramref name="ClassOrder"/> is the class's place in the MCQ adherence report's class order (gender, level order, id); <paramref name="Teacher"/> is null when the class has no teacher name.
/// <paramref name="Status"/> is conducted, pending or skipped.</summary>
public sealed record McqSyllabusRow(
    int ClassId, int ClassOrder, string ClassCode, string Level, string? Teacher, string Location,
    string McqCode, string Topic, string Subject, string Lesson, string McqName, string Status, DateTimeOffset? PublishedAt);

/// <summary>The rows a reader may see of one gender's classes. <paramref name="Complete"/> is false when the query stopped at its row cap, so the rows are not the whole answer.</summary>
public sealed record McqSyllabusData(int Gender, IReadOnlyList<int> GenderChoices, IReadOnlyList<McqSyllabusRow> Rows, bool Complete);

/// <summary>
/// The dataset "MCQ syllabus by class" that classes publishes: the standard MCQs of every class the reader's <c>reports:read</c> reaches, with the classes, order and MCQ order of the MCQ adherence report
/// (domain/McqAdherenceReport.cs). The access rule stays here; the caller of this class only filters, counts and orders.
/// </summary>
public sealed class McqSyllabusDataset
{
    // McqAdherence.ItemsAsync stops at this many rows.
    private const int ItemCap = 200000;

    private readonly NpgsqlDataSource _db;
    private readonly Permissions _permissions;

    internal McqSyllabusDataset(NpgsqlDataSource db, Permissions permissions)
    {
        _db = db;
        _permissions = permissions;
    }

    /// <summary>The rows for the asked gender (the reader's locked gender wins; 2 is ladies, anything else gents), or null when the reader has no access.</summary>
    public async Task<McqSyllabusData?> ReadAsync(Caller caller, int? gender, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var (scope, _) = await ReportScope.OpenAsync(gender == 2 ? "2" : null, _permissions, caller, ct);
        if (scope is null)
        {
            return null;
        }

        var ids = await ReportScope.KeepAssignedAsync(await scope.ClassIdsAsync(_db, 0, ct), _permissions, caller, ct);
        var classes = await ReportClasses.ForIdsAsync(_db, ids, ct);
        var items = await McqAdherence.ItemsAsync(_db, ids, ct);
        var ofClass = items.ToLookup(i => i.ClassId);
        var rows = classes
            .SelectMany((c, order) => ofClass[c.Id].Select(i => new McqSyllabusRow(
                c.Id, order, c.Code, c.Level, c.TeacherName.Length == 0 ? null : c.TeacherName, c.Location, i.Code, i.Topic, i.Subject, i.Lesson, i.Name, i.Status, i.PublishedAt)))
            .ToList();
        var locked = (await _permissions.ReachAsync(caller, "reports:read", ct)).GenderLock;
        return new McqSyllabusData(scope.Gender, locked is int only ? [only] : [1, 2], rows, items.Count < ItemCap);
    }
}
