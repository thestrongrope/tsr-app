using Npgsql;
using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// What one caller is shown by TSR's screens, for the lookups: the classes named to them (the student card: the classes:read reach, and those they may set the MCQ flag in), the classes whose page opens (GET /classes/{id}), the classes whose
/// manage screen opens (classes:update), the genders of the teachers whose page they open (<see cref="TeacherView"/>), the member lookup by token, the closed classes and the transfer class list.
/// </summary>
internal sealed class LookupReach
{
    public required int Token { get; init; }

    public required long? Gender { get; init; }

    public required Reach Read { get; init; }

    public required HashSet<int> Readable { get; init; }

    public required HashSet<int> Flagged { get; init; }

    public required HashSet<int> Updated { get; init; }

    public required HashSet<int> TeacherGenders { get; init; }

    public required bool EveryClass { get; init; }

    public required bool ByToken { get; init; }

    public required bool ClosedClasses { get; init; }

    public required bool Transfers { get; init; }

    public required bool SuperAdmin { get; init; }

    public static async Task<LookupReach> ForAsync(NpgsqlDataSource db, Permissions permissions, Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(caller);
        var mayRead = await permissions.CanAsync(caller, "classes:read", AccessTarget.None, ct);
        var read = await permissions.ReachAsync(caller, "classes:read", ct);
        return new LookupReach
        {
            Token = caller.Token,
            Gender = await ClassGuards.NumericGenderAsync(db, caller, ct),
            Read = read,
            Readable = mayRead ? [.. await permissions.ClassIdsAsync(caller, "classes:read", ct)] : [],
            EveryClass = mayRead && read.All,
            Flagged = mayRead ? [.. await permissions.ClassIdsAsync(caller, "class-students:update", ct)] : [],
            Updated = [.. await permissions.ClassIdsAsync(caller, "classes:update", ct)],
            TeacherGenders = await TeacherGendersAsync(permissions, caller, ct),
            ByToken = await permissions.CanAsync(caller, "members:enrol-by-token", AccessTarget.None, ct),
            ClosedClasses = await permissions.CanAsync(caller, "deactivated-classes:manage", AccessTarget.None, ct),
            Transfers = await permissions.CanAsync(caller, "students:transfer", AccessTarget.None, ct),
            SuperAdmin = await permissions.IsSuperAdminAsync(caller, ct),
        };
    }

    /// <summary>An active class named to the caller.</summary>
    public bool Names(LookupRows.Class c) => Flagged.Contains(c.Id) || Covers(Read, c);

    /// <summary>An active class whose page opens to the caller, by the rule of GET /classes/{id}: who only attends it must be of its gender.</summary>
    public bool Reads(LookupRows.Class c) => Readable.Contains(c.Id) && (c.TeacherToken == Token || Covers(Read, c) || c.Gender == Gender);

    /// <summary>The number of students: of a class the caller teaches or reaches, not one they only attend.</summary>
    public bool Counts(LookupRows.Class c) => c.TeacherToken == Token || Covers(Read, c);

    public bool Manages(int classId) => Updated.Contains(classId);

    /// <summary>City and country: a closed class's only as the transfer class list shows them.</summary>
    public bool Places(LookupRows.Class c) => c.Active || (Transfers && c.Level.Length > 0 && (Read.AssignedOnlyIds is not { } only || only.Contains(c.Id)));

    public bool ViewsTeacher(int gender) => TeacherGenders.Contains(gender is 1 or 2 ? gender : 0);

    /// <summary>The first detail asked for that the caller is shown of nobody, else null.</summary>
    public string? CannotSearchBy(PeopleAsk ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        if (ByToken || TeacherGenders.Count > 0)
        {
            return null;
        }

        var roster = Updated.Count > 0;
        return new[] { ("email", roster ? null : ask.Email), ("phone", roster ? null : ask.Phone), ("city", ask.City), ("country", ask.Country) }
            .FirstOrDefault(d => d.Item2 is not null).Item1;
    }

    private static bool Covers(Reach reach, LookupRows.Class c) => reach.All || (reach.Gender is not null && c.Gender == reach.Gender) || reach.ClassIds.Contains(c.Id);

    // The teacher page's own rule, asked once for each gender a member can be (0: none) of a member who teaches.
    private static async Task<HashSet<int>> TeacherGendersAsync(Permissions permissions, Caller caller, CancellationToken ct)
    {
        HashSet<int> seen = [];
        if (!await permissions.CanAsync(caller, "teachers:lookup", AccessTarget.None, ct))
        {
            return seen;
        }

        foreach (var gender in (int[])[0, 1, 2])
        {
            if (await TeacherView.CanViewAsync(permissions, caller, gender, () => Task.FromResult(true), ct))
            {
                seen.Add(gender);
            }
        }

        return seen;
    }
}
