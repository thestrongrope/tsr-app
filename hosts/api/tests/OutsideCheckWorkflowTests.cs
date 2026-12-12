using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// Nothing on the server can report that the server is down. .github/workflows/outside-check.yml asks the three public addresses from
/// GitHub on a schedule; a failed run is the notice (GitHub mails the owner). These are text checks, as for the image workflow.
/// </summary>
public sealed class OutsideCheckWorkflowTests
{
    private static readonly string Workflow =
        File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), ".github", "workflows", "outside-check.yml"));

    [TestCase("https://api.thestrongrope.com/health")]
    [TestCase("https://thestrongrope.com/")]
    [TestCase("https://app.thestrongrope.com/")]
    public void Each_public_address_is_asked(string address) =>
        Assert.That(Workflow, Does.Contain(address));

    [Test]
    public void It_runs_on_a_schedule_with_a_time_limit_and_no_secret()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Workflow, Does.Match(@"(?m)^\s*schedule:\s*\n\s*- cron:"));
            Assert.That(Workflow, Does.Contain("--max-time"), "a call that hangs must end");
            Assert.That(Workflow, Does.Contain("--fail"), "an error status must fail the run");
            Assert.That(Workflow, Does.Contain("timeout-minutes:"));
            Assert.That(Workflow, Does.Not.Contain("secrets."), "the check needs no secret");
            Assert.That(Workflow, Does.Match(@"(?m)^permissions:\s*\{\}"), "the check needs no access to the repository");
        });
    }
}
