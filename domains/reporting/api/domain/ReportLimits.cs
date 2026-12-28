namespace Tsr.Reporting.Api.Domain;

/// <summary>
/// What one run may cost: the rows of a screen, the rows of a file, and the time to read and calculate (not to draw the PDF). A cut list looks complete, so a run beyond these gives no figures at all.
/// A test lowers them by registering its own.
/// </summary>
internal sealed record ReportLimits(int ScreenRows, int FileRows, TimeSpan Time)
{
    public static ReportLimits Default { get; } = new(10_000, 50_000, TimeSpan.FromSeconds(10));

    public bool AllowsScreen(int rows) => rows <= ScreenRows;

    /// <summary>The same for a report's lines, where the definition may take fewer.</summary>
    public bool AllowsScreen(ReportDefinition definition, int rows)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return AllowsScreen(rows) && rows <= (definition.ScreenRows ?? ScreenRows);
    }

    public bool AllowsFile(int rows) => rows <= FileRows;
}
