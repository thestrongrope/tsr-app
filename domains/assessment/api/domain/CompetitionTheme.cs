namespace Tsr.Assessment.Api.Domain;

/// <summary>The body of a new theme, and of a change with the version it was read at.</summary>
internal sealed record ThemeInput(int? Version, string? Name, string? RulesText);

/// <summary>A theme as a quiz admin reads it.</summary>
internal sealed record ThemeBody(int Id, int Version, string Name, string RulesText, string? BannerUrl, string? FrameUrl);

internal sealed record ThemeList(IReadOnlyList<ThemeBody> Items);

/// <summary>
/// The body of a pick: the quiz's version, the theme (null for "No theme", which empties only the name) and, with <paramref name="Replace"/>, the agreement that
/// the quiz's banner, winners frame and rules text are replaced.
/// </summary>
internal sealed record PickThemeInput(int? Version, int? ThemeId, bool Replace);

/// <summary>The checks of a sent theme (pure).</summary>
internal static class ThemeCheck
{
    private const int MaxName = 100;

    public static string? Error(ThemeInput input)
    {
        var name = input.Name?.Trim();
        return string.IsNullOrEmpty(name)
            ? "Give the theme a name."
            : CompetitionCheck.Text(name, MaxName, "The theme name") ?? CompetitionCheck.Text(input.RulesText?.Trim(), CompetitionCheck.MaxRulesText, "The theme's rules text");
    }
}
