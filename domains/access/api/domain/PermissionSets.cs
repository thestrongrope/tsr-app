namespace Tsr.Access.Api.Domain;

/// <summary>
/// The three permission sets PHP keeps in code, not in the tables (PermissionsModel::MEMBER, OWN, TAUGHT); <c>student-matrix:read:taught</c> (issue 330) and <c>syllabus-copies:request:taught</c> (issue 400) in Taught are this side's own.
/// Each is intersected with the catalog, so a name the catalog lacks is dropped.
/// </summary>
internal static class PermissionSets
{
    /// <summary>Held by every registered member (token above 0).</summary>
    public static readonly IReadOnlyList<string> Member =
    [
        "profile:read:self", "profile:update:self", "account:delete:self",
        "devices:manage:self", "notifications:read:self", "class-requests:create:self",
        "classes:join:self", "classes:read:enrolled", "sessions:read:enrolled",
        "attendance:read:self", "performance:read:self", "quiz-scores:read:self",
        "quizzes:take:enrolled", "quiz-competition:take:all", "syllabus:read:all",
        "content:read:all", "children:read:self", "children:link:self",
        "children-performance:read:self", "parents:manage:self", "feedback:create:self",
    ];

    /// <summary>Held while the user teaches an active class or holds an MCQ flag on one.</summary>
    public static readonly IReadOnlyList<string> Own =
    [
        "classes:read:own", "sessions:create:own", "sessions:update:own",
        "notifications:send:own", "mcqs:manage:own", "class-students:read:own",
        "classes:schedule:own", "parents:add:own",
    ];

    /// <summary>Held while the user teaches an active class. <c>class-students:enrol:taught</c> (issue 390) is switched off: in the catalog, given to nobody (domains/classes/capabilities/teacher-enrol.md).</summary>
    public static readonly IReadOnlyList<string> Taught = ["class-students:update:taught", "parents:add-direct:taught", "student-matrix:read:taught", "syllabus-copies:request:taught"];
}
