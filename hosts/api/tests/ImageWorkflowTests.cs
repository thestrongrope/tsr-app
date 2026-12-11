using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// The workflow that builds the production images on GitHub (.github/workflows/images.yml) must build exactly what the production stack
/// (docker-compose.yml) builds: the same folder, the same Dockerfile and the same target for each image. A service added to the stack
/// with no image built for it would be found only on the day the server stops building. Text checks, as ProductionStackTests.
/// </summary>
public sealed partial class ImageWorkflowTests
{
    private static readonly string Workflow = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), ".github", "workflows", "images.yml"));

    private static readonly string Stack = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "docker-compose.yml"));

    [GeneratedRegex(@"^    build:\n      context: (?<context>\S+)\n(      dockerfile: (?<file>\S+)\n)?(      target: (?<target>\S+)\n)?", RegexOptions.Multiline)]
    private static partial Regex StackBuild();

    [GeneratedRegex(@"^          - image: (?<image>\S+)\n            context: (?<context>\S+)\n            file: (?<file>\S+)\n(            target: (?<target>\S+)\n)?", RegexOptions.Multiline)]
    private static partial Regex WorkflowImage();

    /// <summary>A build as "Dockerfile from the repo root|target": the stack names the Dockerfile from the build's folder, the workflow from the root.</summary>
    private static string Key(string context, string file, string target)
    {
        var path = context == "." ? file : context + "/" + file;
        return path + "|" + target;
    }

    [Test]
    public void The_workflow_builds_every_image_the_stack_builds_and_no_other()
    {
        var stack = StackBuild().Matches(Stack)
            .Select(m => Key(m.Groups["context"].Value, m.Groups["file"].Success ? m.Groups["file"].Value : "Dockerfile", m.Groups["target"].Value))
            .Distinct()
            .Order()
            .ToList();
        var workflow = WorkflowImage().Matches(Workflow)
            .Select(m => Key(".", m.Groups["file"].Value, m.Groups["target"].Value))
            .Order()
            .ToList();

        Assert.That(stack, Has.Count.EqualTo(7), "the stack's builds were not all read");
        Assert.That(workflow, Is.EqualTo(stack));
    }

    [Test]
    public void Each_image_is_built_from_the_folder_its_Dockerfile_expects()
    {
        foreach (Match stack in StackBuild().Matches(Stack))
        {
            var file = stack.Groups["file"].Success ? stack.Groups["file"].Value : "Dockerfile";
            var key = Key(stack.Groups["context"].Value, file, stack.Groups["target"].Value);
            var image = WorkflowImage().Matches(Workflow).Single(m => Key(".", m.Groups["file"].Value, m.Groups["target"].Value) == key);

            Assert.That(image.Groups["context"].Value, Is.EqualTo(stack.Groups["context"].Value), key);
        }
    }

    [Test]
    public void Image_names_are_distinct()
    {
        var names = WorkflowImage().Matches(Workflow).Select(m => m.Groups["image"].Value).ToList();

        Assert.That(names, Is.Unique);
    }

    [Test]
    public void The_web_app_is_built_for_the_production_API_as_the_stack_builds_it()
    {
        Assert.That(Stack, Does.Contain("TSR_API_BASE_URL: ${TSR_APP_API_BASE_URL:-https://api.thestrongrope.com}"));
        Assert.That(Workflow, Does.Contain("build-args: TSR_API_BASE_URL=https://api.thestrongrope.com"));
    }

    [Test]
    public void Images_are_pushed_only_from_main_and_the_job_may_write_packages_and_nothing_else()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Workflow, Does.Contain("push: ${{ github.event_name == 'push' && github.ref == 'refs/heads/main' }}"));
            Assert.That(Workflow, Does.Contain("permissions:\n  contents: read\n  packages: write\n"));
            Assert.That(Workflow, Does.Not.Contain("pull_request_target"));
            Assert.That(Regex.Matches(Workflow, @"secrets\."), Has.Count.EqualTo(1), "only the workflow's own token");
            Assert.That(Workflow, Does.Contain("password: ${{ secrets.GITHUB_TOKEN }}"));
            Assert.That(Regex.Matches(Workflow, @"uses: \S+@(?![0-9a-f]{40}\b)"), Is.Empty, "an action not pinned to a commit");
            Assert.That(Regex.Matches(Workflow, @"uses: \S+@[0-9a-f]{40} # v\d"), Has.Count.EqualTo(4));
        });
    }
}
