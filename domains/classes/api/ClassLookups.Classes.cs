using System.Globalization;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// What classes are looked up by; all given must hold. <paramref name="State"/> is "active", "closed" or "all". <paramref name="Weekday"/> is 1 (Monday) to 7. A closing date is compared with the day the class closed.
/// <paramref name="Missing"/> is "start_date", "language" or "city": the active classes that lack it, for super admins.
/// </summary>
public sealed record ClassAsk(
    string? Code, string? Level, string? Teacher, int? Gender, string? City, string? Country, string? Address, int? Weekday, string State, DateOnly? ClosedFrom, DateOnly? ClosedTo, string? Missing = null);

/// <summary>A weekly time of a class, as a change of classes takes it: a day such as "saturday", a time "19:30" and its timezone.</summary>
public sealed record ClassTime(string Day, string Time, string Timezone);

/// <summary>What only a super admin is told of a class. <paramref name="Format"/> is "online" or "offline".</summary>
public sealed record ClassDetails(
    int ClassId, int? TeacherNumber, string? StartDate, string? Language, string? Format, string? Location, string? Address, IReadOnlyList<string> Tags, IReadOnlyList<ClassTime> Times);

/// <summary>When (YYYY-MM-DD), how and why a class closed, as the closed classes screen says.</summary>
public sealed record ClosedHow(string On, string How, string Why);

/// <summary><paramref name="Students"/> is null for a closed class and for one the caller only attends; <paramref name="Closed"/> is given for a closed class. A city or country the caller is not shown is null.
/// <paramref name="Details"/> is given to a super admin only.</summary>
public sealed record FoundClass(
    string Code, string Level, string? Teacher, string? City, string? Country, IReadOnlyList<string> Times, int? Students, ClosedHow? Closed, ClassDetails? Details = null);

/// <summary>Those found, by code, or why the lookup is refused.</summary>
public sealed record ClassesResult(IReadOnlyList<FoundClass> Classes, string? Refusal);

public sealed partial class ClassLookups
{
    private const string Active = "active";
    private const string ClosedState = "closed";
    private const string NoClosedClasses = "You may not look up closed classes";
    private const string NotPermitted = "You do not have permission to do that";

    public async Task<ClassesResult> FindClassesAsync(Caller caller, ClassAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var sees = await LookupReach.ForAsync(_db, _permissions, caller, ct);
        if (ask.Missing is not null && !sees.SuperAdmin)
        {
            return new ClassesResult([], NotPermitted);
        }

        if (ask.State != Active && !sees.ClosedClasses)
        {
            return new ClassesResult([], NoClosedClasses);
        }

        if (ask.State != Active && !sees.Transfers && (ask.City ?? ask.Country) is not null)
        {
            return new ClassesResult([], "You cannot search closed classes by " + (ask.City is null ? "country" : "city"));
        }

        var classes = await LookupRows.ClassesAsync(_db, ct);
        var closed = ask.State == Active ? [] : await ClosedAsync(ct);
        var pool = classes.Where(c => c.Active ? ask.State != ClosedState && sees.Reads(c) : closed.ContainsKey(c.Id))
            .Select(c => sees.Places(c) ? c : c with { City = null, Country = null })
            .ToList();
        var slots = await ClassCards.SlotsAsync(_db, [.. pool.Select(c => c.Id)], ct);
        var details = sees.SuperAdmin ? await LookupRows.DetailsAsync(_db, [.. pool.Select(c => c.Id)], ct) : [];
        var found = pool
            .Where(c => Fits(c, ask) && (ask.Weekday is null || slots[c.Id].Any(s => s.Day == ask.Weekday)) && ClosedWithin(closed.GetValueOrDefault(c.Id), ask))
            .Where(c => ask.Missing is null || Lacks(c, details[c.Id], ask.Missing))
            .Select(c => new FoundClass(
                c.Code, c.Level, c.Teacher, c.City, c.Country, [.. slots[c.Id].Where(s => s.Day is >= 1 and <= 7).Select(Time)],
                c.Active && sees.Counts(c) ? ClassCards.StudentCount(c.Students, c.ExtraStudents) : null, closed.GetValueOrDefault(c.Id),
                details.TryGetValue(c.Id, out var more) ? Of(c, more, slots[c.Id]) : null))
            .ToList();
        return new ClassesResult(found, null);
    }

    // A member number two accounts hold gives the class twice.
    private async Task<Dictionary<int, ClosedHow>> ClosedAsync(CancellationToken ct) =>
        (await ClosedClasses.LoadAsync(_db, ct)).DistinctBy(c => c.Id).Select(DeactivationView.Summarise).ToDictionary(s => s.Id, s => new ClosedHow(s.EffectiveDate, s.Type, s.Reason));

    private static bool Fits(LookupRows.Class c, ClassAsk ask) =>
        Same(c.Code, ask.Code) && Holds(c.Level, ask.Level) && Holds(c.Teacher, ask.Teacher) && (ask.Gender is null || c.Gender == ask.Gender)
        && Holds(c.City, ask.City) && Holds(c.Country, ask.Country) && Holds(c.Address, ask.Address);

    // With a closing date asked, a class that is active or has no closing day is not one of them.
    private static bool ClosedWithin(ClosedHow? closed, ClassAsk ask)
    {
        if (ask is { ClosedFrom: null, ClosedTo: null })
        {
            return true;
        }

        return closed is not null && DateOnly.TryParseExact(closed.On, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on)
            && on >= (ask.ClosedFrom ?? DateOnly.MinValue) && on <= (ask.ClosedTo ?? DateOnly.MaxValue);
    }

    private static bool Lacks(LookupRows.Class c, LookupRows.Details d, string missing) =>
        missing switch { "start_date" => d.StartedOn is null, "language" => d.LanguageId is null, _ => string.IsNullOrWhiteSpace(c.City) };

    private static ClassDetails Of(LookupRows.Class c, LookupRows.Details d, IEnumerable<ClassCards.Slot> slots) => new(
        c.Id, c.TeacherToken, d.StartedOn, ClassWrites.LanguageName(d.LanguageId), d.Format?.ToLowerInvariant(), c.Address, d.Address, d.Tags,
        [.. slots.Where(s => s.Day is >= 1 and <= 7).Select(s => ClassChangeLines.TimeOf(s.Day, s.Hour, s.Minute, s.Timezone))]);

    private static string Time(ClassCards.Slot s) =>
        string.Create(CultureInfo.InvariantCulture, $"{(DayOfWeek)(s.Day % 7)} {s.Hour:00}:{s.Minute:00} {s.Timezone}").TrimEnd();
}
