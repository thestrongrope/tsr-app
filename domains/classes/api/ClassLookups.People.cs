using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>What people are looked up by; all given must hold. <paramref name="Role"/> is "student", "teacher" or "none" (in no class). <paramref name="Phone"/> is digits only.</summary>
public sealed record PeopleAsk(
    string? Name, int? Number, string? Email, string? Phone, string? ClassCode, string? Level, string? Teacher, string? City, string? Country, int? Gender, string? Role);

/// <summary>A class of a person, as <paramref name="As"/> "student" or "teacher". A level or teacher the caller is not shown is null.</summary>
public sealed record PersonClass(string Code, string? Level, string? Teacher, string As);

/// <summary>One person, once. A city, country, email or phone the caller is not shown is null.</summary>
public sealed record FoundPerson(
    string Name, int Number, IReadOnlyList<string> Roles, string? City, string? Country, string? Email, string? Phone, IReadOnlyList<PersonClass> Classes, IReadOnlyList<PersonClass> ClassesBefore);

/// <summary>Those found, by name and number, or why the lookup is refused.</summary>
public sealed record PeopleResult(IReadOnlyList<FoundPerson> People, string? Refusal);

public sealed partial class ClassLookups
{
    private const string AsStudent = "student";
    private const string AsTeacher = "teacher";
    private const string InNoClass = "none";
    private const string TooManyPeople = "Too many people match. Add another detail";

    public async Task<PeopleResult> FindPeopleAsync(Caller caller, PeopleAsk ask, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(ask);
        var sees = await LookupReach.ForAsync(_db, _permissions, caller, ct);
        if (sees.CannotSearchBy(ask) is { } hidden)
        {
            return new PeopleResult([], "You cannot search by " + hidden);
        }

        var classes = await LookupRows.ClassesAsync(_db, ct);
        var people = await LookupRows.PeopleAsync(_db, ask, AskedClasses(ask, sees, classes), ct);
        if (people.Count >= LookupRows.MaxPeople)
        {
            return new PeopleResult([], TooManyPeople);
        }

        var links = (await LookupRows.LinksAsync(_db, [.. people.Select(p => p.Token)], ct)).ToLookup(l => l.Token);
        var all = new EveryClass(classes);
        var found = people
            .Select(p => Seen(p, [.. links[p.Token]], sees, all))
            .OfType<FoundPerson>()
            .Where(p => Fits(p, ask))
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Number)
            .ToList();
        return new PeopleResult(found, null);
    }

    private sealed class EveryClass(IReadOnlyList<LookupRows.Class> classes)
    {
        public Dictionary<int, LookupRows.Class> ById { get; } = classes.ToDictionary(c => c.Id);

        public ILookup<int, LookupRows.Class> ByTeacher { get; } = classes.Where(c => c.TeacherToken is not null).ToLookup(c => c.TeacherToken!.Value);
    }

    // The classes a class, level or teacher asked for can mean: only those the caller is shown. Null when none of the three is asked.
    private static int[]? AskedClasses(PeopleAsk ask, LookupReach sees, IReadOnlyList<LookupRows.Class> classes) =>
        ask is { ClassCode: null, Level: null, Teacher: null }
            ? null
            : [.. classes.Where(c => c.Active && sees.Names(c) && Same(c.Code, ask.ClassCode) && Holds(c.Level, ask.Level) && Holds(TeacherOf(c, sees), ask.Teacher)).Select(c => c.Id)];

    // The person as the caller sees them; null when no screen shows them to the caller.
    private static FoundPerson? Seen(LookupRows.Person person, IReadOnlyList<LookupRows.Link> links, LookupReach sees, EveryClass classes)
    {
        var attended = links.Where(l => l.Current && classes.ById.TryGetValue(l.ClassId, out var c) && c.Active).ToList();
        var student = attended.Where(l => sees.Names(classes.ById[l.ClassId])).ToList();
        var teacher = person.Teaches && sees.ViewsTeacher(person.Gender);
        var noClass = attended.Count == 0 && sees.EveryClass;
        if (student.Count == 0 && !teacher && !noClass)
        {
            return null;
        }

        var place = teacher || sees.ByToken;
        var contacts = place || attended.Any(l => l.OnRoster && classes.ById[l.ClassId].Opens && sees.Manages(l.ClassId));
        var taught = teacher ? classes.ByTeacher[person.Token].ToList() : [];
        var now = student.Select(l => Entry(classes.ById[l.ClassId], AsStudent, sees))
            .Concat(taught.Where(c => c.Active && sees.Names(c)).Select(c => Entry(c, AsTeacher, sees)));
        var current = attended.Select(l => l.ClassId).ToHashSet();
        var before = links.Where(l => !current.Contains(l.ClassId) && classes.ById.TryGetValue(l.ClassId, out var c) && WasIn(l, c, sees))
            .Select(l => Entry(classes.ById[l.ClassId], AsStudent, sees))
            .Concat(taught.Where(c => !c.Active && c.Level.Length > 0).Select(c => Entry(c, AsTeacher, sees)));
        return new FoundPerson(
            person.Name, person.Token, Roles(student.Count > 0, teacher, noClass && !teacher),
            place ? person.City : null, place ? person.Country : null, contacts ? person.Email : null, contacts ? person.Phone : null,
            Ordered(now), Ordered(before));
    }

    // A class a student left: the member lookup shows all of them; the manage screen, those removed (not moved) from an active class the caller may update.
    private static bool WasIn(LookupRows.Link link, LookupRows.Class c, LookupReach sees) =>
        sees.ByToken || (c.Active && link.Removed && c.Opens && sees.Manages(c.Id));

    private static List<string> Roles(bool student, bool teacher, bool none)
    {
        List<string> roles = [];
        if (student)
        {
            roles.Add(AsStudent);
        }

        if (teacher)
        {
            roles.Add(AsTeacher);
        }

        if (none)
        {
            roles.Add(InNoClass);
        }

        return roles;
    }

    // A teacher's class is on their page. A student's has its level as the student card names it (closed: the closed classes screen).
    private static PersonClass Entry(LookupRows.Class c, string role, LookupReach sees)
    {
        var named = role == AsTeacher || (c.Active ? sees.Names(c) : sees.ClosedClasses);
        return new PersonClass(c.Code, named ? c.Level : null, role == AsTeacher ? c.Teacher : TeacherOf(c, sees), role);
    }

    // The teacher of a class only where its page opens: the MCQ flag alone names the class and level.
    private static string? TeacherOf(LookupRows.Class c, LookupReach sees) => (c.Active ? sees.Reads(c) : sees.ClosedClasses) ? c.Teacher : null;

    private static List<PersonClass> Ordered(IEnumerable<PersonClass> entries) =>
        [.. entries.Distinct().OrderBy(e => e.Code, StringComparer.Ordinal).ThenBy(e => e.As, StringComparer.Ordinal)];

    // What the database could not decide: the role, the classes, and a detail filter against what this caller is shown.
    private static bool Fits(FoundPerson person, PeopleAsk ask)
    {
        var shown = (ask.Email is null || person.Email is not null) && (ask.Phone is null || person.Phone is not null)
            && (ask.City is null || person.City is not null) && (ask.Country is null || person.Country is not null);
        var role = ask.Role is null || person.Roles.Contains(ask.Role);
        var inClass = ask is { ClassCode: null, Level: null, Teacher: null }
            || person.Classes.Any(c => Same(c.Code, ask.ClassCode) && Holds(c.Level, ask.Level) && (ask.Teacher is null || (c.As == AsStudent && Holds(c.Teacher, ask.Teacher))));
        return shown && role && inClass;
    }
}
