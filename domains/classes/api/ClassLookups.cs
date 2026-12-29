using Npgsql;
using Tsr.Access.Api;
using Tsr.Classes.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api;

/// <summary>
/// The people and class lookups of a member's connected AI app (REP-R120 to R129). Each row and each detail is what a screen shows that caller: the student card, the manage screen's roster, the teacher page, the card of a member in no class,
/// the member lookup, the closed classes and the transfer class list. A filter on a hidden detail matches nothing, so no answer says who is there. Read straight from the database: the search index holds no contact details, places or closed classes.
/// </summary>
public sealed partial class ClassLookups
{
    private readonly NpgsqlDataSource _db;
    private readonly Permissions _permissions;

    internal ClassLookups(NpgsqlDataSource db, Permissions permissions)
    {
        _db = db;
        _permissions = permissions;
    }

    private static bool Holds(string? whole, string? part) => part is null || (whole?.Contains(part, StringComparison.OrdinalIgnoreCase) ?? false);

    private static bool Same(string? whole, string? asked) => asked is null || string.Equals(whole?.Trim(), asked, StringComparison.OrdinalIgnoreCase);
}
