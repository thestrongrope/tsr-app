using System.Globalization;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// What classes are looked up by; all given must hold. <paramref name="State"/> is "active", "closed" or "all". <paramref name="Weekday"/> is 1 (Monday) to 7. A closing date is compared with the day the class closed.
/// </summary>
public sealed record ClassAsk(
    string? Code, string? Level, string? Teacher, int? Gender, string? City, string? Country, string? Address, int? Weekday, string State, DateOnly? ClosedFrom, DateOnly? ClosedTo);

/// <summary>When (YYYY-MM-DD), how and why a class closed, as the closed classes screen says.</summary>
public sealed record ClosedHow(string On, string How, string Why);

/// <summary><paramref name="Students"/> is null for a closed class and for one the caller only attends; <paramref name="Closed"/> is given for a closed class. A city or country the caller is not shown is null.</summary>
public sealed record FoundClass(string Code, string Level, string? Teacher, string? City, string? Country, IReadOnlyList<string> Times, int? Students, ClosedHow? Closed);

/// <summary>Those found, by code, or why the lookup is refused.</summary>
public sealed record ClassesResult(IReadOnlyList<FoundClass> Classes, string? Refusal);

public sealed partial class ClassLookups
{
    private const string Active = "active";
    private const string ClosedState = "closed";
    private const string NoClosedClasses = "You may not look up closed classes";

    public async Task<ClassesResult> FindClassesAsync(Caller caller, ClassAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var sees = await LookupReach.ForAsync(_db, _permissions, caller, ct);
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
        var found = pool
            .Where(c => Fits(c, ask) && (ask.Weekday is null || slots[c.Id].Any(s => s.Day == ask.Weekday)) && ClosedWithin(closed.GetValueOrDefault(c.Id), ask))
            .Select(c => new FoundClass(
                c.Code, c.Level, c.Teacher, c.City, c.Country, [.. slots[c.Id].Where(s => s.Day is >= 1 and <= 7).Select(Time)],
                c.Active && sees.Counts(c) ? ClassCards.StudentCount(c.Students, c.ExtraStudents) : null, closed.GetValueOrDefault(c.Id)))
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

    private static string Time(ClassCards.Slot s) =>
        string.Create(CultureInfo.InvariantCulture, $"{(DayOfWeek)(s.Day % 7)} {s.Hour:00}:{s.Minute:00} {s.Timezone}").TrimEnd();
}
