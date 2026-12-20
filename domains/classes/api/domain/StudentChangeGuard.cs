using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>
/// The guard of the two slices that add and remove one student: <c>students:enrol</c> first (a coordinator runs no second check), then the teacher's right on the class's level.
/// A teacher's adds are limited to 30 an hour per member (issue 390): adding a token shows that member's name, so tokens must not be run through in bulk.
/// </summary>
internal static class StudentChangeGuard
{
    public const string TooManyAdds = "Too many students added. Please wait a while and try again.";

    private const int TeacherAddsAnHour = 30;
    private const int HourSeconds = 3600;

    /// <summary>By which right the caller may change this class's students.</summary>
    internal enum Right
    {
        None,
        Enrol,
        Teacher,
    }

    public static async Task<Right> RightAsync(Permissions permissions, Caller caller, ClassGuards.ClassHead head, CancellationToken ct)
    {
        var target = AccessTarget.ForClass(head.Id);
        if (await permissions.CanAsync(caller, "students:enrol", target, ct))
        {
            return Right.Enrol;
        }

        var taught = await permissions.CanAsync(caller, "class-students:enrol", target, ct);
        return TeacherEnrolRules.MayChange(false, taught, head.LevelId) ? Right.Teacher : Right.None;
    }

    public static async Task<bool> MayAsync(Permissions permissions, Caller caller, ClassGuards.ClassHead head, CancellationToken ct) =>
        await RightAsync(permissions, caller, head, ct) != Right.None;

    /// <summary>Counts one add by a teacher; false once the hour's allowance is spent. Every other right is never limited here.</summary>
    public static bool AllowsAdd(Right right, MemberRateLimit limit, Caller caller) =>
        right != Right.Teacher || limit.Allow("teacher_enrol", caller.Token, TeacherAddsAnHour, HourSeconds);
}
