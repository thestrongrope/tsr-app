using System.Data.Common;
using Npgsql;
using Tsr.Access.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Access.Api;

/// <summary>
/// The module's public interface, not a slice: every handler asks it what a caller may do. It loads the
/// caller's role, grants and class facts once per request and hands them to <see cref="AccessEngine"/>, which
/// holds PHP's rules (PermissionsModel). An action is <c>resource:action</c> (no scope), as in PHP's can().
/// </summary>
public sealed class Permissions
{
    /// <summary>The super admin role as it is now, asked on the caller's transaction: a change asks it after it has its locks, so that a role taken away while it waited stops it.</summary>
    public static async Task<bool> IsStillSuperAdminAsync(DbTx tx, Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(tx);
        ArgumentNullException.ThrowIfNull(caller);
        var role = await tx.ScalarAsync<int>($"select roleid from access.user_roles where user_id = {caller.UserId} limit 1", ct);
        return caller.Token != 0 && role == ClassAccessRules.RoleSuperAdmin;
    }

    private readonly NpgsqlDataSource _source;
    private readonly IClassScopes _classes;
    private readonly Dictionary<int, UserAccess> _resolved = [];
    private IReadOnlyList<string>? _catalog;

    // Each read runs on its own short pooled connection and never inside another: no path holds two connections of the data source at once.
    internal Permissions(NpgsqlDataSource source, IClassScopes classes)
    {
        _source = source;
        _classes = classes;
    }

    /// <summary>
    /// May the caller do <paramref name="action"/> on <paramref name="target"/>? An action the catalog does not
    /// know throws: it is a bug in the calling code, not a refusal. A class target must be an active class.
    /// </summary>
    public async Task<bool> CanAsync(Caller caller, string action, AccessTarget target, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(target);
        await RequireKnownAsync(action, ct);

        var state = await ResolveAsync(caller, ct);
        var targetClass = target.ClassId is int classId ? await _classes.ActiveClassAsync(classId, ct) : null;
        return AccessEngine.Check(state, action, target, targetClass);
    }

    /// <summary>The active classes the caller may do the action on: <see cref="CanAsync"/> for each of them, the classes read once.</summary>
    public async Task<IReadOnlyList<int>> ClassIdsAsync(Caller caller, string action, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        await RequireKnownAsync(action, ct);
        var state = await ResolveAsync(caller, ct);
        var classes = await _classes.ActiveClassesAsync(ct);
        return [.. classes.Where(c => AccessEngine.Check(state, action, AccessTarget.ForClass(c.Id), c)).Select(c => c.Id)];
    }

    /// <summary>What a list for <paramref name="action"/> may show: all, one gender, and/or a set of class ids (PHP managedReach, searchReach, genderLock and assignedOnlyIds).</summary>
    public async Task<Reach> ReachAsync(Caller caller, string action, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        await RequireKnownAsync(action, ct);
        return AccessEngine.ReachOf(await ResolveAsync(caller, ct), action, caller.Token);
    }

    /// <summary>The users who hold the action over everything, by their role or by name: for telling them something or for choosing one of them (an MCQ's reviewer), never to decide what a caller may do.</summary>
    public async Task<IReadOnlyList<int>> HoldersAsync(string action, CancellationToken ct)
    {
        await RequireKnownAsync(action, ct);
        var permission = action + ":all";
        return await _source.ListAsync(
            $"""
                select g.user_id as "Id" from access.user_permissions g where g.permission = {permission}::citext and g.revoked_at is null
                union
                select r.user_id as "Id" from access.user_roles r join access.role_permissions p on p.roleid = r.roleid where p.permission = {permission}::citext
                limit 1000
                """,
            row => row.Int("Id"),
            ct);
    }

    /// <summary>Every permission the caller holds and what their scopes resolve to (the body of GET /me/permissions).</summary>
    public Task<UserAccess> ForUserAsync(Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return ResolveAsync(caller, ct);
    }

    /// <summary>
    /// As <see cref="ForUserAsync"/>, for the routes that show a member what they may do: a database failure is
    /// <see cref="PermissionsUnavailableException"/> (PHP forUser), which those routes answer with 503 instead of an empty answer.
    /// </summary>
    internal async Task<UserAccess> ForUserOrUnavailableAsync(Caller caller, CancellationToken ct)
    {
        try
        {
            return await ResolveAsync(caller, ct);
        }
        // The PostgreSQL provider reports a transient failure (a lost connection, a command timeout) as an InvalidOperationException around the database exception.
        catch (Exception e) when (e is DbException or InvalidOperationException { InnerException: DbException })
        {
            throw new PermissionsUnavailableException("Permissions storage is unreadable", e);
        }
    }

    /// <summary>
    /// Drops what this request resolved for the user, so the next question reads the database again. A handler that
    /// changes a user's grants, role or rules calls it before it answers with that user's view (PHP reads live rows every time).
    /// </summary>
    internal void Forget(int userId) => _resolved.Remove(userId);

    internal async Task<bool> IsKnownAsync(string action, CancellationToken ct) =>
        AccessEngine.IsKnown(await CatalogAsync(ct), action);

    /// <summary>The scopes the caller holds the action in (PHP scopesOf); the action must be known.</summary>
    internal async Task<IReadOnlyList<string>> ScopesOfAsync(Caller caller, string action, CancellationToken ct)
    {
        await RequireKnownAsync(action, ct);
        return AccessEngine.HeldScopes(await ResolveAsync(caller, ct), action);
    }

    /// <summary>The caller's role id (0 when the user holds no role): the <c>roleid</c> of GET /me.</summary>
    public async Task<int> RoleIdAsync(Caller caller, CancellationToken ct) =>
        await _source.ScalarAsync<int>($"select u.roleid from access.user_roles as u where u.user_id = {caller.UserId} limit 1", ct) ?? 0;

    /// <summary>Is the caller a super admin now? The role is read fresh each time: never a cached answer, and no named grant counts.</summary>
    public async Task<bool> IsSuperAdminAsync(Caller caller, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return await RoleIdAsync(caller, ct) == ClassAccessRules.RoleSuperAdmin;
    }

    private async Task RequireKnownAsync(string action, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        if (!await IsKnownAsync(action, ct))
        {
            throw new ArgumentException("Unknown permission: " + action, nameof(action));
        }
    }

    private async Task<IReadOnlyList<string>> CatalogAsync(CancellationToken ct)
    {
        if (_catalog is null)
        {
            var names = await _source.ListAsync($"""select p.name as "Name" from access.permissions as p""", row => row.Text("Name"), ct);
            // Ordinal order, which is MariaDB's order for these names (db tests and the Hurl parity file prove it).
            _catalog = names.Order(StringComparer.Ordinal).ToList();
        }

        return _catalog;
    }

    private async Task<UserAccess> ResolveAsync(Caller caller, CancellationToken ct)
    {
        if (_resolved.TryGetValue(caller.UserId, out var cached))
        {
            return cached;
        }

        // A guest (token 0) holds nothing: PHP stops here too, before reading any grant.
        var state = caller.Token == 0 ? UserAccess.None : await LoadAsync(caller, ct);
        _resolved[caller.UserId] = state;
        return state;
    }

    private async Task<UserAccess> LoadAsync(Caller caller, CancellationToken ct)
    {
        var stored = await StoredAsync(caller, ct);
        _catalog ??= stored.Catalog.Order(StringComparer.Ordinal).ToList();
        var memberships = await _classes.MembershipsAsync(caller.Token, ct);
        IReadOnlyList<ClassFacts> assigned = stored.HasRules ? await AssignedClassesAsync(caller.Token, ct) : [];
        return AccessEngine.Resolve(new AccessInputs(_catalog, stored.RoleId, stored.Names, memberships, assigned));
    }

    /// <summary>What access itself stores about one user, read in one command because every signed-in request pays for it.</summary>
    internal sealed record StoredAccess(int RoleId, string[] Catalog, string[] Names, bool HasRules);

    // The role, the catalog, the role's grants with the user's live named grants (PHP: role_permissions union
    // user_permissions), and whether the user holds a live class access rule (few do; their rules are read after).
    private async Task<StoredAccess> StoredAsync(Caller caller, CancellationToken ct)
    {
        var rows = await _source.ListAsync(
            $"""
                with r as (select coalesce((select roleid from access.user_roles where user_id = {caller.UserId}), 0)::int as roleid)
                select r.roleid as "RoleId",
                       array(select name::text from access.permissions) as "Catalog",
                       array(select g.permission::text from (
                           select permission from access.role_permissions where roleid = r.roleid
                           union
                           select permission from access.user_permissions where user_id = {caller.UserId} and revoked_at is null) g) as "Names",
                       exists(select 1 from access.class_access_rules where token = {caller.Token} and revoked_at is null) as "HasRules"
                from r
                """,
            row => new StoredAccess(row.Int("RoleId"), row.TextArray("Catalog"), row.TextArray("Names"), row.Bool("HasRules")),
            ct);
        return rows[0];
    }

    private async Task<IReadOnlyList<ClassFacts>> AssignedClassesAsync(int token, CancellationToken ct)
    {
        var rules = await LiveRulesAsync(token, ct);
        if (rules.Count == 0)
        {
            return [];
        }

        return RuleMatcher.Assigned(rules, await _classes.ActiveClassesAsync(ct));
    }

    private async Task<IReadOnlyList<AccessRule>> LiveRulesAsync(int token, CancellationToken ct)
    {
        var rules = await _source.ListAsync(
            $"""
                select c.id as "Id", c.gender as "Gender"
                from access.class_access_rules as c
                where c.token = {token} and c.revoked_at is null
                """,
            row => new RuleRow(row.Int("Id"), row.IntOrNull("Gender")),
            ct);
        if (rules.Count == 0)
        {
            return [];
        }

        var ids = rules.Select(r => r.Id).ToArray();
        var conditions = await _source.ListAsync(
            $"""
                select c.field as "Field", c.level_id as "LevelId", c.negate as "Negate", c.rule_id as "RuleId", c.value as "Value"
                from access.class_access_rule_conditions as c
                where c.rule_id = any({ids})
                """,
            row => new ConditionRow(row.Int("RuleId"), row.Text("Field"), row.Bool("Negate"), row.TextOrNull("Value"), row.IntOrNull("LevelId")),
            ct);
        return rules
            .Select(r => new AccessRule(
                r.Gender,
                conditions.Where(c => c.RuleId == r.Id).Select(c => new RuleCondition(c.Field, c.Negate, c.Value, c.LevelId)).ToList()))
            .ToList();
    }

    private sealed record RuleRow(int Id, int? Gender);

    private sealed record ConditionRow(int RuleId, string Field, bool Negate, string? Value, int? LevelId);
}
