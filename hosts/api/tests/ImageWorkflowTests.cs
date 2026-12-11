using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// The production stack (docker-compose.yml) builds nothing: it pulls the images that .github/workflows/images.yml builds and publishes on GitHub.
/// The two files must name the same images, each image must be built from the Dockerfile and target it always was, and the deploy must be
/// asked for only after every image is published. Text checks, as ProductionStackTests.
/// </summary>
public sealed partial class ImageWorkflowTests
{
    private static readonly string Workflow = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), ".github", "workflows", "images.yml"));

    private static readonly string Stack = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "docker-compose.yml"));

    [GeneratedRegex(@"^    image: ghcr\.io/thestrongrope/tsr-app/(?<image>[a-z-]+):(?<tag>\S+)\n(?<next>.*)\n", RegexOptions.Multiline)]
    private static partial Regex StackImage();

    [GeneratedRegex(@"^          - image: (?<image>\S+)\n            context: (?<context>\S+)\n            file: (?<file>\S+)\n(            target: (?<target>\S+)\n)?", RegexOptions.Multiline)]
    private static partial Regex WorkflowImage();

    [Test]
    public void The_workflow_builds_every_image_the_stack_pulls_and_no_other()
    {
        var stack = StackImage().Matches(Stack).Select(m => m.Groups["image"].Value).Distinct().Order().ToList();
        var workflow = WorkflowImage().Matches(Workflow).Select(m => m.Groups["image"].Value).Order().ToList();

        Assert.That(stack, Has.Count.EqualTo(7), "the stack's images were not all read");
        Assert.That(workflow, Is.EqualTo(stack));
    }

    /// <summary>
    /// The server compiles nothing (the deployment tool runs "up --build", so one build block would bring the compiling back), every one of our
    /// images is asked for again at each deploy (without it a server that holds "latest" keeps the old one), and one setting names the whole set.
    /// </summary>
    [Test]
    public void The_stack_builds_nothing_and_pulls_each_image_at_every_deploy_under_one_tag()
    {
        var images = StackImage().Matches(Stack);

        Assert.Multiple(() =>
        {
            Assert.That(Stack, Does.Not.Match(@"(?m)^\s*build\s*:"));
            Assert.That(images, Has.Count.EqualTo(9), "nine services run our images");
            Assert.That(images.Select(m => m.Groups["tag"].Value), Has.All.EqualTo("${TSR_IMAGE_TAG:-latest}"));
            Assert.That(images.Select(m => m.Groups["next"].Value), Has.All.EqualTo("    pull_policy: always"));
        });
    }

    /// <summary>What each image is: the stack no longer says it, so the workflow's list is the one place. A changed row here is a changed production image.</summary>
    [TestCase("api", ".", "hosts/api/Dockerfile", "native")]
    [TestCase("migrate", ".", "hosts/api/Dockerfile", "migrate")]
    [TestCase("site-build", ".", "hosts/site/Dockerfile", "")]
    [TestCase("site", "hosts/site", "hosts/site/Dockerfile.server", "")]
    [TestCase("app", ".", "hosts/app/Dockerfile", "")]
    [TestCase("notifier", "hosts/notifier", "hosts/notifier/Dockerfile", "")]
    [TestCase("embeddings", "hosts/embeddings", "hosts/embeddings/Dockerfile", "")]
    public void Each_image_is_built_from_its_folder_Dockerfile_and_target(string image, string context, string file, string target)
    {
        var row = WorkflowImage().Matches(Workflow).Single(m => m.Groups["image"].Value == image);

        Assert.Multiple(() =>
        {
            Assert.That(row.Groups["context"].Value, Is.EqualTo(context));
            Assert.That(row.Groups["file"].Value, Is.EqualTo(file));
            Assert.That(row.Groups["target"].Value, Is.EqualTo(target));
        });
    }

    [Test]
    public void Image_names_are_distinct()
    {
        var names = WorkflowImage().Matches(Workflow).Select(m => m.Groups["image"].Value).ToList();

        Assert.That(names, Is.Unique);
    }

    [Test]
    public void The_web_app_is_built_for_the_production_API()
    {
        Assert.That(Workflow, Does.Contain("build-args: TSR_API_BASE_URL=https://api.thestrongrope.com"));
    }

    [Test]
    public void Images_are_pushed_only_from_main_and_the_job_may_write_packages_and_nothing_else()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Workflow, Does.Contain("push: ${{ github.event_name == 'push' && github.ref == 'refs/heads/main' }}"));
            Assert.That(Workflow, Does.Contain("\npermissions:\n  contents: read\n\n"), "the workflow's default is read only");
            Assert.That(Regex.Matches(Workflow, @"packages: write"), Has.Count.EqualTo(1), "only the job that publishes may write packages");
            Assert.That(Workflow, Does.Contain("    timeout-minutes: 45\n    permissions:\n      contents: read\n      packages: write\n"));
            Assert.That(Workflow, Does.Not.Contain("pull_request_target"));
            Assert.That(Regex.Matches(Workflow, @"secrets\."), Has.Count.EqualTo(2), "the workflow's own token and the deploy hook's address");
            Assert.That(Workflow, Does.Contain("password: ${{ secrets.GITHUB_TOKEN }}"));
            Assert.That(Regex.Matches(Workflow, @"uses: \S+@(?![0-9a-f]{40}\b)"), Is.Empty, "an action not pinned to a commit");
            Assert.That(Regex.Matches(Workflow, @"uses: \S+@[0-9a-f]{40} # v\d"), Has.Count.EqualTo(4));
        });
    }

    /// <summary>
    /// The deploy is asked for by this workflow, after every image of the push is published (the deployment tool no longer deploys at the push,
    /// when no image exists yet), from main only, by a job that holds no permission and fails when the hook did not queue a deploy.
    /// </summary>
    [Test]
    public void The_deploy_hook_is_called_from_main_after_every_image_is_published()
    {
        var deploy = Regex.Match(Workflow, @"(?ms)^  deploy:\n(?<body>.*)").Groups["body"].Value;

        Assert.Multiple(() =>
        {
            Assert.That(deploy, Does.Contain("    needs: build\n"));
            Assert.That(deploy, Does.Contain("    if: github.event_name == 'push' && github.ref == 'refs/heads/main'\n"));
            Assert.That(deploy, Does.Contain("    permissions: {}\n"));
            // The hook's address is a secret of this environment, which GitHub gives to runs of main only: another branch's workflow cannot start a deploy.
            Assert.That(deploy, Does.Contain("    environment: production\n"));
            Assert.That(deploy, Does.Contain("DEPLOY_HOOK: ${{ secrets.DOKPLOY_DEPLOY_HOOK }}"));
            Assert.That(deploy, Does.Contain(@"test ""$status"" = ""200"""));
            Assert.That(deploy, Does.Not.Contain("uses:"));
            Assert.That(Workflow, Does.Contain("      fail-fast: false\n"), "needs: build waits for all seven images");
        });
    }
}
