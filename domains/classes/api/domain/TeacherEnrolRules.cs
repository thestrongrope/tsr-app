using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// Who may add one student to a class or remove one (issue 390, capabilities/teacher-enrol.md): a holder of <c>students:enrol</c> on the class, or a teacher of it
/// (<c>class-students:enrol</c>, access's taught set) when its level is one of the open levels. The levels are matched by their ids, as the Student Matrix does
/// (class_levels 1 SALMAN, 2 ABUZAR, 3 MIQDAD, 4 AMMAR, 5 BILAL); any other id, a future level included, is closed.
/// The teacher's right is switched off since 25 Dec 2026: access gives <c>class-students:enrol</c> to nobody, so today only <c>students:enrol</c> passes.
/// </summary>
internal static class TeacherEnrolRules
{
    private const int Miqdad = 3;
    private const int Ammar = 4;
    private const int Bilal = 5;

    public static bool IsOpenLevel(int? levelId) => levelId is Miqdad or Ammar or Bilal;

    public static bool MayChange(bool holdsEnrol, bool holdsTaughtEnrol, int? levelId) =>
        holdsEnrol || (holdsTaughtEnrol && IsOpenLevel(levelId));
}
