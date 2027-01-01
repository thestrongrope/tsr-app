using Tsr.Shared.Api;

namespace Tsr.Access.Api.Domain;

/// <summary>The rules of teams that need no database (issue 200).</summary>
internal static class TeamRules
{
    public const string Manage = "teams:manage";
    public const int MaxName = 100;

    private static readonly string[] Positions = ["coordinator", "data_administrator", "member"];
    private static readonly string[] Rhythms = ["weekly", "fortnightly", "monthly", "when_needed", "does_not_meet"];

    /// <summary>The one answer to "whose side does this holder reach": the union of the sides of the held scopes all, gents and ladies. No other scope counts.</summary>
    public static int[] GendersOf(IReadOnlyList<string> scopes) => [.. scopes.SelectMany(AccessEngine.FixedGenders).Distinct().Order()];

    public static bool IsPosition(string position) => Positions.Contains(position, StringComparer.Ordinal);

    /// <summary>One of the ways a team or group should meet.</summary>
    public static bool IsRhythm(string rhythm) => Rhythms.Contains(rhythm, StringComparer.Ordinal);

    /// <summary>The name as it is kept (trimmed, 1 to 100 code points, no NUL), or null when it cannot be.</summary>
    public static string? NameOf(string typed)
    {
        var name = PhpText.Trim(typed);
        return name.Length > 0 && PhpText.CodePointCount(name) <= MaxName && !name.Contains('\0', StringComparison.Ordinal) ? name : null;
    }
}
