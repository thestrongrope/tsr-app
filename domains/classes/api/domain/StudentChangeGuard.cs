using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>The guard of the two slices that add and remove one student: <c>students:enrol</c> first (a coordinator runs no second check), then the teacher's right on the class's level.</summary>
internal static class StudentChangeGuard
{
    public static async Task<bool> MayAsync(Permissions permissions, Caller caller, ClassGuards.ClassHead head, CancellationToken ct)
    {
        var target = AccessTarget.ForClass(head.Id);
        if (await permissions.CanAsync(caller, "students:enrol", target, ct))
        {
            return true;
        }

        var taught = await permissions.CanAsync(caller, "class-students:enrol", target, ct);
        return TeacherEnrolRules.MayChange(false, taught, head.LevelId);
    }
}
