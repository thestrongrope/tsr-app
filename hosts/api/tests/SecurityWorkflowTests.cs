using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// .github/workflows/security.yml checks a release before it is merged into main, and once a week what is released. A scanner reads all our code and
/// one was taken over before, so each is pinned and gets no secret. Text checks, as ImageWorkflowTests.
/// </summary>
public sealed class SecurityWorkflowTests
{
    private static readonly string Root = RouteCatalog.RepoRoot();

    private static readonly string Workflow = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "security.yml"));

    private static readonly string Images = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "images.yml"));

    [Test]
    public void It_runs_on_every_release_pull_request_and_every_week()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Workflow, Does.Contain("  pull_request:\n    branches: [main]\n  schedule:\n    - cron:"), "no path filter: every release is checked");
            Assert.That(Workflow, Does.Contain("\n  workflow_dispatch:\n"), "a release whose last commit says [skip ci] starts it by hand");
            Assert.That(Workflow, Does.Not.Contain("continue-on-error"), "a finding must stop the release");
            Assert.That(Workflow, Does.Contain("    if: github.event_name != 'schedule'\n    permissions:\n      contents: read\n      packages: write\n    uses: ./.github/workflows/images.yml\n"));
        });
    }

    [Test]
    public void It_gets_no_secret_and_every_action_is_pinned()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Workflow, Does.Contain("\npermissions: {}\n"));
            Assert.That(Workflow, Does.Not.Contain("secrets.").And.Not.Contain("secrets: inherit").And.Not.Contain("pull_request_target"));
            Assert.That(Regex.Matches(Workflow, @"uses: (?!\./)\S+@(?![0-9a-f]{40} # v\d)"), Is.Empty, "an action not pinned to a commit");
            Assert.That(
                Regex.Count(Workflow, "actions/checkout@"),
                Is.EqualTo(Regex.Count(Workflow, "persist-credentials: false")),
                "a checkout that leaves the token on disk");
        });
    }

    [TestCase("trivy.sh", 1)]
    [TestCase("gitleaks.sh", 1)]
    [TestCase("code.sh", 2)]
    public void Each_scanner_is_a_container_named_by_its_digest(string script, int scanners)
    {
        var text = File.ReadAllText(Path.Combine(Root, "tools", "security", script));

        Assert.Multiple(() =>
        {
            Assert.That(Regex.Matches(text, @"(?m)^[A-Z]+=\S+@sha256:[0-9a-f]{64} # \d"), Has.Count.EqualTo(scanners));
            Assert.That(text, Does.Contain("set -euo pipefail"), "a scanner that did not run must fail the check");
        });
    }

    /// <summary>The scan of a release's images is a step of the workflow that builds them, so there is one list of images.</summary>
    [Test]
    public void Every_image_built_for_a_pull_request_is_scanned()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Images, Does.Contain("\n  workflow_call:\n"));
            Assert.That(Images, Does.Contain("      - name: Scan ${{ matrix.image }}\n        if: github.event_name != 'push'\n"));
            Assert.That(Images, Does.Contain("tools/security/trivy.sh"));
        });
    }

    /// <summary>The weekly scan takes its list from the production stack itself, so an image of others that is added there is scanned too.</summary>
    [Test]
    public void The_weekly_scan_reads_every_image_of_the_production_stack()
    {
        Assert.That(Workflow, Does.Contain("sed -nE 's/^ +image: //p' docker-compose.yml"));
    }

    /// <summary>A fault we accept in an image of others is reported again after its day, so it is never forgotten.</summary>
    [Test]
    public void Every_accepted_fault_of_an_outside_image_has_an_end_date()
    {
        var accepted = File.ReadAllLines(Path.Combine(Root, "tools/security/outside.trivyignore")).Where(line => line.Length > 0 && line[0] != '#');

        Assert.That(accepted, Is.Not.Empty.And.All.Match(@"^CVE-\d{4}-\d+ exp:\d{4}-\d{2}-\d{2}$"));
    }

    /// <summary>Each image we run does so without root rights, except the two web servers: nginx starts as root and serves as its own user.</summary>
    [TestCase("hosts/api/Dockerfile")]
    [TestCase("hosts/site/Dockerfile")]
    [TestCase("hosts/notifier/Dockerfile")]
    [TestCase("hosts/embeddings/Dockerfile")]
    public void A_service_does_not_run_as_root(string dockerfile)
    {
        var text = File.ReadAllText(Path.Combine(Root, dockerfile));

        Assert.That(text, Does.Match(@"(?m)^USER (?!root|0)\w+"));
    }
}
