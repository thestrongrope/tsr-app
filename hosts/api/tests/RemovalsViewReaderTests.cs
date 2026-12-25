using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// classes.v_removals holds the removal reason, free text about a person. The database cannot keep it from another domain (one API role), so this does: of the code that runs,
/// only membership (its one reader) and the migration that makes the view may name it.
/// </summary>
public sealed class RemovalsViewReaderTests
{
    private const string View = "v_removals";

    private static readonly string[] Roots = ["domains", "hosts", "shared"];

    [Test]
    public void Only_membership_reads_the_removals_view()
    {
        var root = RouteCatalog.RepoRoot();
        var naming = Roots.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(IsRunTimeSource)
            .Where(path => File.ReadAllText(Path.Combine(root, path)).Contains(View, StringComparison.Ordinal))
            .ToList();

        Assert.That(naming, Does.Contain("domains/membership/api/domain/RemovedRegistrations.cs"), "the scan finds the reader");
        Assert.That(naming.Where(path => !path.StartsWith("domains/membership/", StringComparison.Ordinal) && !path.EndsWith("_RemovalsView.cs", StringComparison.Ordinal)), Is.Empty);
    }

    private static bool IsRunTimeSource(string path) =>
        !path.Contains("/bin/", StringComparison.Ordinal) && !path.Contains("/obj/", StringComparison.Ordinal) && !path.Contains("/tests/", StringComparison.Ordinal) && !path.EndsWith(".Tests.cs", StringComparison.Ordinal);
}
