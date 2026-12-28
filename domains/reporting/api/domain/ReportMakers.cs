using Tsr.Access.Api;
using Tsr.Platform.Api;
using Tsr.Shared.Api;

namespace Tsr.Reporting.Api.Domain;

/// <summary>What a reader may do with reports people make. Only the maker changes a report; a super admin may also stop sharing or delete one that is shared.</summary>
internal sealed record ReportMakers(bool MayMake, bool IsSuperAdmin)
{
    public const string Permission = "saved-reports:create";

    private const int SuperAdmin = 1;

    public static async Task<ReportMakers> OfAsync(Permissions permissions, Caller caller, CancellationToken ct) => new(
        await permissions.CanAsync(caller, Permission, AccessTarget.None, ct), await permissions.RoleIdAsync(caller, ct) == SuperAdmin);

    public bool MayChange(MadeReportSaved report, Caller caller) => MayMake && report.MakerId == caller.UserId;

    /// <summary>Delete it or stop sharing it. A maker may do so even when they may no longer make reports.</summary>
    public bool MayRemove(MadeReportSaved report, Caller caller) => report.MakerId == caller.UserId || (IsSuperAdmin && report.Shared);
}
