using Tsr.Access.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>
/// What a reader of reports may do with the reports people make: everyone who may open reports makes and changes their own. <paramref name="MayShare"/> shares one with everyone.
/// Only the maker changes a report; a super admin may also stop sharing or delete one that is shared.
/// </summary>
internal sealed record ReportMakers(bool MayShare, bool IsSuperAdmin)
{
    private const string SharePermission = "saved-reports:create";

    private const int SuperAdmin = 1;

    public static async Task<ReportMakers> OfAsync(Permissions permissions, Caller caller, CancellationToken ct) => new(
        await permissions.CanAsync(caller, SharePermission, AccessTarget.None, ct), await permissions.RoleIdAsync(caller, ct) == SuperAdmin);

    /// <summary>Change it or name it. What is shared reaches everyone, so that takes the permission to share.</summary>
    public bool MayChange(MadeReportSaved report, Caller caller) => report.MakerId == caller.UserId && (MayShare || !report.Shared);

    /// <summary>Delete it or stop sharing it.</summary>
    public bool MayRemove(MadeReportSaved report, Caller caller) => report.MakerId == caller.UserId || (IsSuperAdmin && report.Shared);
}
