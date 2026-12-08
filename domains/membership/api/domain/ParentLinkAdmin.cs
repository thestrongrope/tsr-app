using Tsr.Access.Api;
using Tsr.Shared.Api;

namespace Tsr.Membership.Api.Domain;

/// <summary>Which genders of child a caller may manage parent links for (PHP <c>GuardiansModel::mayManageLinks</c> and the scope of <c>adminLinks</c>).</summary>
internal sealed record ManagedGenders(bool Gents, bool Ladies)
{
    public bool Any => Gents || Ladies;
}

/// <summary>The gender rule the two staff parent-link slices over all members share (a helper moves here on its second user).</summary>
internal static class ParentLinkAdmin
{
    public const string ManageParents = "parents:manage";
    public const int GentsGender = 1;
    public const int LadiesGender = 2;

    /// <summary>parents:manage asked for each of the two genders; <c>can()</c> with no target is true for any scope, so a gender is always named.</summary>
    public static async Task<ManagedGenders> ManagedAsync(Permissions permissions, Caller caller, CancellationToken ct) =>
        new(
            await permissions.CanAsync(caller, ManageParents, AccessTarget.ForGender(GentsGender), ct),
            await permissions.CanAsync(caller, ManageParents, AccessTarget.ForGender(LadiesGender), ct));
}
