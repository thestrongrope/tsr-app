using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Tsr.Host.Api.Tests;

/// <summary>
/// The production stack (docker-compose.yml) must never carry what the dev and test stacks carry: synthetic members, the sign-in
/// emulator, a published port or a secret's value. These are text checks: a person can break each of them with one pasted line.
/// </summary>
public sealed partial class ProductionStackTests
{
    private static readonly string[] RequiredSettings =
        ["TSR_DB_OWNER_PASSWORD", "TSR_APP_DB_PASSWORD", "TSR_ELASTICSEARCH_PASSWORD", "TSR_FIREBASE_PROJECT_ID"];

    private static readonly string[] LongRunningServices = ["db", "db-backup", "db-backup-offsite", "gotenberg", "elasticsearch", "embeddings", "notifier", "api", "workers", "site", "app"];

    /// <summary>The file without its comments: a comment may name what the stack must not contain.</summary>
    private static readonly string Stack = string.Join(
        '\n',
        File.ReadAllLines(Path.Combine(RouteCatalog.RepoRoot(), "docker-compose.yml")).Where(line => !line.TrimStart().StartsWith('#')));

    /// <summary>A YAML key that names a secret, at the start of its line (so the text of a "is not set" message is not read as a key).</summary>
    [GeneratedRegex(@"^\s*[A-Z0-9_]*(PASSWORD|_B64):\s+(?<value>.*)$", RegexOptions.Multiline)]
    private static partial Regex SecretSetting();

    [GeneratedRegex(@"Password=(?<value>[^;""]*)")]
    private static partial Regex ConnectionPassword();

    [GeneratedRegex(@"\$\{(?<name>[A-Z0-9_]+)(?<rest>[^}]*)\}")]
    private static partial Regex Reference();

    [TestCase("seed")]
    [TestCase("synthetic")]
    [TestCase("emulator")]
    [TestCase("Development")]
    public void No_synthetic_data_and_no_emulator(string forbidden) =>
        Assert.That(Stack, Does.Not.Contain(forbidden).IgnoreCase);

    [Test]
    public void No_secret_has_a_value()
    {
        var values = SecretSetting().Matches(Stack).Select(m => m.Groups["value"].Value.Trim().Trim('"'))
            .Concat(ConnectionPassword().Matches(Stack).Select(m => m.Groups["value"].Value))
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(values, Is.Not.Empty);
            Assert.That(values, Has.All.Match(@"^\$\{[A-Z0-9_]+(:[?-][^}]*)?\}$"));
            Assert.That(Stack, Does.Not.Contain("local-only"));
        });
    }

    /// <summary>
    /// The server's proxy reaches the API itself; the gateway of the dev and test stacks has no job in production. The site's server
    /// serves files and forwards only the Library path (the test below): it mounts no configuration, so nothing more can be forwarded from this file.
    /// </summary>
    [Test]
    public void No_second_proxy() =>
        Assert.That(Stack, Does.Not.Match(@"(?m)^  gateway:").And.Not.Contain("hosts/gateway").And.Not.Contain("conf.d"));

    /// <summary>The older links PHP's website shared keep their class, MCQ, invite or guide: the text half. The other half asks nginx for each address in the "selftest" stage of hosts/app/Dockerfile.</summary>
    [Test]
    public void The_account_host_sends_the_older_shared_links_to_the_page_they_meant()
    {
        var folder = Path.Combine(RouteCatalog.RepoRoot(), "hosts", "app");
        var config = File.ReadAllText(Path.Combine(folder, "nginx.conf"));

        Assert.That(config, Does.Contain("return 302 https://app.thestrongrope.com/$old_link;"));
        foreach (var page in new[] { "#/join/$class", "#/mcq/$mcq", "#/link/$invite", "#/guide.php?guide=$slug", "#/class-registration" })
        {
            Assert.That(config, Does.Contain($"\"{page}\";"));
        }

        Assert.That(File.ReadAllText(Path.Combine(folder, "Dockerfile")), Does.Contain("FROM server AS selftest").And.Contain("sh /selftest.sh"));
    }

    /// <summary>
    /// TC-SITE-R15-01, the text half: the site's server is built from hosts/site/Dockerfile.server, whose one setting answers an
    /// unknown address with the site's own not-found page. The other half runs inside that file's "selftest" build stage.
    /// </summary>
    // A cached main.dart.js kept the old app in browsers and at the CDN for up to 30 minutes after release 0.14.1 (10 Dec 2026).
    // Since 12 Dec 2026 the image build names the compiled app after its content (hosts/app/web-build-version.sh), so that
    // file may be kept for a year, and only the files that name the build must be asked for again.
    [Test]
    public void The_web_app_s_server_tells_browsers_to_ask_again_for_the_files_that_name_the_build()
    {
        var config = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "app", "nginx.conf"));
        var rule = Regex.Match(config, @"location ~ \^/\((?<files>[^)]*)\)\$ \{\s*add_header Cache-Control ""no-cache"";").Groups["files"].Value;

        Assert.That(rule, Does.Contain(@"index\.html").And.Contain(@"flutter_bootstrap\.js").And.Contain(@"flutter_service_worker\.js").And.Contain(@"version\.json"));
    }

    /// <summary>
    /// The compiled app may be kept by a browser only under a name of its own content: the image build gives it one, the server
    /// lets exactly such names be kept (and answers 404 for one it does not hold), and the plain name main.dart.js is kept nowhere.
    /// </summary>
    [Test]
    public void The_web_app_s_compiled_script_is_kept_only_under_a_name_of_its_content()
    {
        var root = RouteCatalog.RepoRoot();
        var config = File.ReadAllText(Path.Combine(root, "hosts", "app", "nginx.conf"));
        var dockerfile = File.ReadAllText(Path.Combine(root, "hosts", "app", "Dockerfile"));
        var versioned = Regex.Match(config, @"location ~ \^/main\\\.dart\\\.\[0-9a-f\]\+\\\.js\$ \{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.Multiple(() =>
        {
            Assert.That(dockerfile, Does.Match(@"(?m)^RUN \./web-build-version\.sh build/web$"), "the image build does not rename the compiled app");
            Assert.That(versioned, Does.Contain("try_files $uri =404;").And.Contain(@"add_header Cache-Control ""public, max-age=31536000, immutable"";"));
            Assert.That(Regex.Count(config, "immutable"), Is.EqualTo(1), "only the versioned script may be kept without asking");
        });
    }

    /// <summary>
    /// A browser that has opened the web app once keeps to https for it, so an http link never ends at its "no secure connection" page (26 Dec 2026).
    /// nginx drops the server's own add_header lines in a location that has one, so each such location repeats the header.
    /// </summary>
    [Test]
    public void The_web_app_s_server_tells_browsers_to_keep_to_https_on_every_answer()
    {
        const string KeepToHttps = @"add_header Strict-Transport-Security ""max-age=2592000"" always;";
        var config = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "app", "nginx.conf"));
        var app = Regex.Match(config, @"(?ms)^server \{\n(?<body>.*?)^\}").Groups["body"].Value;
        var withHeaders = Regex.Matches(app, @"(?ms)^    location (?<name>[^\n]+) \{\n(?<body>.*?)^    \}").Where(m => m.Groups["body"].Value.Contains("add_header", StringComparison.Ordinal)).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(app, Does.Match("(?m)^    " + Regex.Escape(KeepToHttps)), "the server itself does not send the header");
            Assert.That(withHeaders, Has.Count.EqualTo(2), "the locations with headers of their own");
            Assert.That(withHeaders.Where(m => !m.Groups["body"].Value.Contains(KeepToHttps, StringComparison.Ordinal)).Select(m => m.Groups["name"].Value), Is.Empty, "locations that drop the header");
            Assert.That(config, Does.Not.Contain("includeSubDomains").And.Not.Contain("preload"), "the rule is for the web app's own address only");
        });
    }

    [Test]
    public void The_site_server_answers_an_unknown_address_with_the_site_s_own_page()
    {
        var site = Regex.Match(Stack, @"(?ms)^  site:\n(?<body>.*?)(?=^  \S|\z)").Groups["body"].Value;
        var dockerfile = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "site", "Dockerfile.server"));
        var config = SiteServerConfig();

        Assert.Multiple(() =>
        {
            Assert.That(site, Does.Contain(Image("site")));
            Assert.That(dockerfile, Does.Contain("COPY nginx.conf /etc/nginx/conf.d/default.conf"));
            Assert.That(dockerfile, Does.Contain("AS selftest").And.Contain("selftest.sh"));
            Assert.That(config, Does.Contain("error_page 404 /404.html;"));
            Assert.That(config, Does.Contain("listen 80;").And.Contain("root /usr/share/nginx/html;").And.Contain("index index.html;"));
            Assert.That(config, Does.Contain("absolute_redirect off;"));
        });
    }

    /// <summary>
    /// The site's server forwards one path and nothing else: /api/v1/ goes to the API of the same stack, because released app builds
    /// read the Library at the website's own host name. Every redirect is relative but three: a shared join or quiz link goes to the
    /// web app's host, which finishes it, and the MCQ video that released app builds open goes to the content host, which holds the
    /// media that is not in the repository. No other line names a host.
    /// </summary>
    [Test]
    public void The_site_server_configuration_forwards_only_the_library_path_and_names_only_the_web_app_and_content_hosts()
    {
        var config = SiteServerConfig();
        Assert.That(config, Does.Contain("return 307 https://app.thestrongrope.com/join/$code$is_args$args;"));
        Assert.That(config, Does.Contain("return 307 https://app.thestrongrope.com/mcq/$code$is_args$args;"));
        config = Regex.Replace(config, @"(?m)^.*return 307 https://app\.thestrongrope\.com/(join|mcq)/\$code\$is_args\$args;\n", "");

        const string videoRedirect = "        return 302 https://content.thestrongrope.com/video-guides/mcq-conduction-guide.mp4;\n";
        Assert.That(config, Does.Contain("location = /video-guides/mcq-conduction-guide.mp4 {\n" + videoRedirect));
        config = config.Replace(videoRedirect, "");

        Assert.Multiple(() =>
        {
            Assert.That(config, Does.Contain("location ^~ /api/v1/ {").And.Contain("set $tsr_api http://api:8080;").And.Contain("proxy_pass $tsr_api;"));
            Assert.That(Regex.Matches(config, "proxy_pass"), Has.Count.EqualTo(1));
            Assert.That(config, Does.Contain("proxy_connect_timeout").And.Contain("proxy_read_timeout"));
            Assert.That(config, Does.Not.Contain("fastcgi_pass"));
            Assert.That(config, Does.Not.Contain("upstream"));
            Assert.That(config, Does.Not.Contain("thestrongrope"));
        });
    }

    private static string SiteServerConfig() =>
        File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "site", "nginx.conf"));

    [Test]
    public void The_site_tells_search_engines_not_to_crawl_it_unless_the_deployment_says_otherwise() =>
        Assert.That(Stack, Does.Contain("TSR_SITE_NO_CRAWL: ${TSR_SITE_NO_CRAWL:-true}"));

    /// <summary>TC-LIB-R32-02: the image holds the content, the API settings point at it, and a one-off job loads it after the migration.</summary>
    [Test]
    public void The_stack_loads_the_image_s_content_at_each_deploy()
    {
        var load = Service("content-load");
        var dockerfile = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "api", "Dockerfile"));

        Assert.Multiple(() =>
        {
            Assert.That(Stack, Does.Contain("TSR_CONTENT_DIR: /var/tsr/content"));
            foreach (var folder in (string[])["articles", "categories", "pages"])
            {
                Assert.That(dockerfile, Does.Match(@"(?m)^COPY content/" + folder + @"/ /var/tsr/content/" + folder + @"/\s*$"), folder);
            }

            Assert.That(load, Does.Contain(Image("api")));
            Assert.That(load, Does.Contain(@"command: [""--load-content""]"));
            Assert.That(load, Does.Contain("<<: *api-environment"));
            Assert.That(load, Does.Match(@"migrate:\s+condition: service_completed_successfully"));
        });
    }

    /// <summary>
    /// Issue 108: the API, the workers and the content load run the native image; only the migrate job, which needs Entity Framework, runs the JIT one.
    /// Both are targets of the one Dockerfile. Production pulls them as the published images "api" and "migrate" (ImageWorkflowTests holds each
    /// image to its target); the dev stack (and so the test stack and its lanes) builds the same targets.
    /// </summary>
    [TestCase("api", "api")]
    [TestCase("workers", "api")]
    [TestCase("content-load", "api")]
    [TestCase("migrate", "migrate")]
    public void Each_production_service_runs_its_published_image_of_the_api(string service, string image) =>
        Assert.That(Service(service), Does.Contain(Image(image)));

    /// <summary>The dev stack's half of issue 108.</summary>
    [TestCase("docker-compose.dev.yml", "api", "native")]
    [TestCase("docker-compose.dev.yml", "workers", "native")]
    [TestCase("docker-compose.dev.yml", "migrate", "migrate")]
    public void Each_service_runs_its_build_of_the_api_image(string file, string service, string target)
    {
        var lines = File.ReadAllLines(Path.Combine(RouteCatalog.RepoRoot(), file)).Where(line => !line.TrimStart().StartsWith('#'));
        var block = ServiceIn(string.Join('\n', lines), service);

        Assert.Multiple(() =>
        {
            Assert.That(block, Does.Contain("dockerfile: hosts/api/Dockerfile"));
            Assert.That(block, Does.Match(@"(?m)^\s+target: " + target + @"\s*$"));
        });
    }

    /// <summary>Issue 108: the native target holds the one binary on the runtime dependencies image, no .NET runtime; the migrate target is the JIT build on the ASP.NET image.</summary>
    [Test]
    public void The_native_image_carries_no_dotnet_runtime_and_the_migrate_image_is_the_jit_build()
    {
        var dockerfile = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "api", "Dockerfile"));
        var native = Stage(dockerfile, "native");
        var migrate = Stage(dockerfile, "migrate");

        Assert.Multiple(() =>
        {
            Assert.That(native, Does.StartWith("FROM mcr.microsoft.com/dotnet/runtime-deps:"));
            Assert.That(native, Does.Match(@"(?m)^ENTRYPOINT \[""/app/Tsr\.Host\.Api""\]\s*$"));
            Assert.That(native, Does.Not.Contain("dotnet\""));
            Assert.That(migrate, Does.StartWith("FROM mcr.microsoft.com/dotnet/aspnet:"));
            Assert.That(migrate, Does.Match(@"(?m)^ENTRYPOINT \[""dotnet"", ""Tsr\.Host\.Api\.dll""\]\s*$"));
            Assert.That(dockerfile, Does.Contain("-p:PublishAot=false"));
            Assert.That(dockerfile.TrimEnd(), Does.EndWith(native.TrimEnd()), "the native target is the last stage, so a build without a target gets it");
        });
    }

    // One stage of a Dockerfile: from its "FROM ... AS name" line to the next FROM.
    private static string Stage(string dockerfile, string name)
    {
        var stage = Regex.Match(dockerfile, @"(?ms)^FROM [^\n]* AS " + Regex.Escape(name) + @"\s*$.*?(?=^FROM |\z)");
        Assert.That(stage.Success, Is.True, "no stage " + name);
        return stage.Value;
    }

    /// <summary>TC-LIB-D10-01: the API image holds the three text folders and the lecture file, and never the publication files (187 MB the API does not read).</summary>
    [Test]
    public void The_api_image_carries_the_text_content_and_not_the_files()
    {
        var copies = File.ReadAllLines(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "api", "Dockerfile"))
            .Where(line => line.StartsWith("COPY content", StringComparison.Ordinal))
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(copies, Has.Count.EqualTo(4));
            Assert.That(copies, Has.None.Match(@"^COPY content/? "), "the whole content folder");
            Assert.That(copies, Has.None.Contain("downloads"));
        });
    }

    /// <summary>The version check and the release notes read the catalog copied into the image; without the setting every build is allowed and no upgrade can be forced.</summary>
    [Test]
    public void The_api_reads_the_app_version_catalog_copied_into_its_image()
    {
        var root = RouteCatalog.RepoRoot();
        Assert.Multiple(() =>
        {
            Assert.That(Stack, Does.Contain("TSR_APP_VERSIONS_FILE: /etc/tsr/app_versions.json"));
            Assert.That(
                File.ReadAllLines(Path.Combine(root, "hosts", "api", "Dockerfile")),
                Has.Member("COPY domains/platform/app_versions.json /etc/tsr/app_versions.json"));
            Assert.That(File.Exists(Path.Combine(root, "domains", "platform", "app_versions.json")), Is.True);
        });
    }

    /// <summary>TC-LIB-R36-01: the site image copies the publication files into the program's static files folder, which the build copies to /site/downloads/.</summary>
    [Test]
    public void The_site_image_carries_the_publication_files()
    {
        var dockerfile = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "site", "Dockerfile"));
        var finalStage = dockerfile[dockerfile.LastIndexOf("FROM ", StringComparison.Ordinal)..];

        Assert.Multiple(() =>
        {
            Assert.That(finalStage, Does.Match(@"(?m)^COPY content/downloads/ \./wwwroot/downloads/\s*$"));
            Assert.That(finalStage, Does.Match(@"(?m)^WORKDIR /app\s*$"));
        });
    }

    /// <summary>TC-LIB-R33-01: the site is built only from the content the job has loaded.</summary>
    [Test]
    public void The_site_is_built_only_after_the_content_is_loaded() =>
        Assert.That(Service("site-build"), Does.Match(@"content-load:\s+condition: service_completed_successfully"));

    /// <summary>TC-VIDEOS-01: an empty channel setting would switch the Home videos off; unset, the API reads the channel in the code.</summary>
    [Test]
    public void The_stack_does_not_switch_the_videos_off() =>
        Assert.That(Stack, Does.Not.Contain("TSR_YOUTUBE_CHANNEL_ID"));

    /// <summary>The test stack and the lanes mount their synthetic folder over the image's content, so they never read the real set.</summary>
    [Test]
    public void The_test_stack_mounts_its_own_content_over_the_image_s()
    {
        var dev = File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "docker-compose.dev.yml"));

        Assert.That(dev, Does.Contain(":/var/tsr/content:ro"));
    }

    /// <summary>TC-SRCH-Q5-01 (the text half): the embedding service is built from hosts/embeddings, is reached only by the other services (no port, no profile, no setting that holds a secret) and may not take more than 1 GB.</summary>
    [Test]
    public void The_embedding_service_is_internal_limited_to_one_gigabyte_and_built_from_its_folder()
    {
        var embeddings = Service("embeddings");

        Assert.Multiple(() =>
        {
            Assert.That(embeddings, Does.Contain(Image("embeddings")));
            Assert.That(embeddings, Does.Match(@"(?ms)deploy:\s+resources:\s+limits:\s+memory: 1G"));
            Assert.That(embeddings, Does.Not.Match(@"(?m)^\s*(ports|profiles|environment)\s*:"));
        });
    }

    /// <summary>Plan 3.5 and 3.7: the API is told where the embedding service is and the evaluated weight (0.25). The lecture file is named for the workers only (the one service that runs the feed), and the native image they run carries it (12a, owner decision a): no mount.</summary>
    [Test]
    public void The_api_is_given_the_embedding_service_and_the_semantic_weight_and_the_workers_the_lecture_file_in_the_image()
    {
        var environment = Regex.Match(Stack, @"(?ms)environment: &api-environment\n(?<body>.*?)(?=^    \S)").Groups["body"].Value;
        var workers = Service("workers");
        var native = Stage(File.ReadAllText(Path.Combine(RouteCatalog.RepoRoot(), "hosts", "api", "Dockerfile")), "native");

        Assert.Multiple(() =>
        {
            Assert.That(environment, Does.Contain("TSR_EMBEDDINGS_URL: http://embeddings:8000"));
            Assert.That(environment, Does.Contain("TSR_LECTURES_SEMANTIC_WEIGHT: \"0.25\""));
            Assert.That(environment, Does.Not.Contain("TSR_LECTURES_FILE"));
            Assert.That(workers, Does.Contain("TSR_LECTURES_FILE: /var/tsr/lectures/lectures.ndjson"));
            Assert.That(workers, Does.Not.Contain("volumes:"));
            Assert.That(native, Does.Match(@"(?m)^COPY content/lectures/lectures\.ndjson /var/tsr/lectures/lectures\.ndjson\s*$"));
        });
    }


    /// <summary>The dev stack passes the lecture settings through, as it does the Elasticsearch address (empty unless the test stack or a lane sets them), and mounts the lecture folder for the workers.</summary>
    [Test]
    public void The_dev_stack_passes_the_lecture_settings_through_and_mounts_the_lecture_folder()
    {
        var lines = File.ReadAllLines(Path.Combine(RouteCatalog.RepoRoot(), "docker-compose.dev.yml")).Where(line => !line.TrimStart().StartsWith('#'));
        var dev = string.Join('\n', lines);

        Assert.Multiple(() =>
        {
            Assert.That(ServiceIn(dev, "api"), Does.Contain("TSR_EMBEDDINGS_URL: ${TSR_EMBEDDINGS_URL:-}").And.Contain("TSR_LECTURES_SEMANTIC_WEIGHT: ${TSR_LECTURES_SEMANTIC_WEIGHT:-}"));
            Assert.That(ServiceIn(dev, "workers"), Does.Contain("TSR_LECTURES_FILE: ${TSR_LECTURES_FILE:-}").And.Contain(":/var/tsr/lectures:ro"));
        });
    }

    /// <summary>The dev stack (and so the test stack and its lanes) has the same service under the profile "workers": the default test stack runs it, a lane does not unless it asks (tools/test-stack.sh).</summary>
    [Test]
    public void The_dev_stack_has_the_embedding_service_under_the_workers_profile()
    {
        var lines = File.ReadAllLines(Path.Combine(RouteCatalog.RepoRoot(), "docker-compose.dev.yml")).Where(line => !line.TrimStart().StartsWith('#'));
        var embeddings = ServiceIn(string.Join('\n', lines), "embeddings");

        Assert.Multiple(() =>
        {
            Assert.That(embeddings, Does.Contain("context: hosts/embeddings"));
            Assert.That(embeddings, Does.Contain("profiles: [\"workers\"]"));
            Assert.That(embeddings, Does.Not.Match(@"(?m)^\s*ports\s*:"));
        });
    }

    /// <summary>The image pins what makes a vector: an exact fastembed in the project file and a lock the build may not change.</summary>
    [Test]
    public void The_embedding_image_builds_from_the_lock_with_an_exact_fastembed()
    {
        var folder = Path.Combine(RouteCatalog.RepoRoot(), "hosts", "embeddings");
        var dockerfile = File.ReadAllText(Path.Combine(folder, "Dockerfile"));

        Assert.Multiple(() =>
        {
            Assert.That(File.ReadAllText(Path.Combine(folder, "pyproject.toml")), Does.Match(@"""fastembed==\d+\.\d+\.\d+"""));
            Assert.That(File.Exists(Path.Combine(folder, "uv.lock")), Is.True);
            Assert.That(dockerfile, Does.Contain("uv sync --frozen"));
            Assert.That(dockerfile, Does.Contain("EMBEDDING_MODEL=BAAI/bge-small-en-v1.5"));
            Assert.That(dockerfile, Does.Not.Contain("pip install"));
            Assert.That(dockerfile, Does.Contain("HEALTHCHECK").And.Contain("python -c"));
        });
    }

    /// <summary>
    /// WA-R3: the WhatsApp gateway has no authentication of its own, so it has no port; its session files are on a named volume; it is built from
    /// hosts/notifier, holds no setting at all (no secret, and not the switch that turns WhatsApp off), and the API and workers are told where it is.
    /// </summary>
    [Test]
    public void The_whatsapp_gateway_has_no_port_keeps_its_session_on_a_volume_and_is_known_to_the_api()
    {
        var notifier = Service("notifier");
        var api = Regex.Match(Stack, @"(?ms)environment: &api-environment\n(?<body>.*?)(?=^    \S)").Groups["body"].Value;

        Assert.Multiple(() =>
        {
            Assert.That(notifier, Does.Contain(Image("notifier")));
            Assert.That(notifier, Does.Not.Match(@"(?m)^\s*(ports|profiles|environment|depends_on)\s*:"));
            Assert.That(notifier, Does.Contain("- notifier-auth:/app/whatsapp-auth"));
            // The gateway has no authentication, so only the API and the workers share a network with it: no other service of the stack can ask it to send.
            Assert.That(notifier, Does.Match(@"(?m)^    networks:\n      - notifier-net\n(?!      - )"));
            Assert.That(Service("workers"), Does.Contain("      - notifier-net\n"));
            Assert.That(Service("api"), Does.Contain("      - notifier-net\n"));
            Assert.That(Regex.Matches(Stack, "- notifier-net"), Has.Count.EqualTo(3), "only the gateway, the API and the workers are on its network");
            Assert.That(Regex.IsMatch(Stack, @"(?m)^networks:\n  notifier-net:\n"), Is.True, "the network is declared, and not as internal: the gateway must reach WhatsApp");
            Assert.That(Stack, Does.Not.Contain("internal: true"));
            Assert.That(notifier, Does.Contain("healthcheck:").And.Contain("\"node\""));
            Assert.That(Regex.IsMatch(Stack, @"(?m)^volumes:\n(  \S+:\n)*  notifier-auth:\n"), Is.True, "the volume is declared");
            Assert.That(Stack, Does.Not.Contain("NOTIFIER_DISABLE_WHATSAPP"));
            Assert.That(api, Does.Contain("TSR_NOTIFIER_URL: http://notifier:3000"));
        });
    }

    private static string Service(string name) => ServiceIn(Stack, name);

    /// <summary>The line that names one of our published images (.github/workflows/images.yml builds it; ImageWorkflowTests holds the two together).</summary>
    private static string Image(string name) => "image: ghcr.io/thestrongrope/tsr-app/" + name + ":${TSR_IMAGE_TAG:-latest}\n";

    private static string ServiceIn(string stack, string name)
    {
        var block = Regex.Match(stack, @"(?ms)^  " + Regex.Escape(name) + @":\n(?<body>.*?)(?=^  \S|\z)");
        Assert.That(block.Success, Is.True, "no service " + name);
        return block.Groups["body"].Value;
    }

    /// <summary>
    /// The web copy of the member app: built from hosts/app/Dockerfile as a release build (no sign-in test double is named), with the API's public
    /// address compiled in: api.thestrongrope.com unless the setting names another. It is reached only through the deployment tool's proxy and is given no setting at run time.
    /// </summary>
    [Test]
    public void The_web_app_is_a_release_build_for_the_api_s_public_address()
    {
        var app = Service("app");

        Assert.Multiple(() =>
        {
            Assert.That(app, Does.Contain(Image("app")));
            Assert.That(app, Does.Not.Contain("TSR_AUTH"));
            Assert.That(app, Does.Not.Match(@"(?m)^\s*(ports|profiles|environment|volumes|depends_on)\s*:"));
            Assert.That(app, Does.Contain("healthcheck:"));
        });
    }

    [Test]
    public void The_database_is_dumped_to_its_own_volume_and_each_dump_is_restored_before_it_is_kept()
    {
        var backup = Regex.Match(Stack, @"(?ms)^  db-backup:\n(?<body>.*?)(?=^  \S|\z)").Groups["body"].Value;

        Assert.Multiple(() =>
        {
            Assert.That(backup, Does.Contain("image: postgres:18"), "the dump must be made by the server's own version");
            Assert.That(backup, Does.Contain("- db-backups:/backups"));
            Assert.That(Stack, Does.Match(@"(?m)^volumes:[\s\S]*^  db-backups:"), "the dumps must outlive the container");
            Assert.That(backup, Does.Not.Contain("db-data"), "the backup service must not reach the database's own files");
            Assert.That(backup, Does.Match(@"timeout \S+ pg_dump --format=custom"), "a dump that hangs must end");
            Assert.That(backup, Does.Match(@"timeout \S+ pg_restore --exit-on-error"), "a dump is kept only after it restored");
            Assert.That(backup, Does.Contain("dropdb --if-exists"), "the restored copy must not stay");
            Assert.That(backup, Does.Contain("-mtime +"), "old dumps must be removed");
            Assert.That(backup, Does.Contain("PGPASSWORD: ${TSR_DB_OWNER_PASSWORD:?"));
            Assert.That(backup, Does.Match(@"migrate:\s+condition: service_completed_successfully"), "never beside a schema change");
        });
    }

    /// <summary>
    /// The copy off the server leaves encrypted, is checked, and can neither change the dumps nor reach the database. Its settings are
    /// optional, so a missing one never stops a release, but it says so in its log and never reports success.
    /// </summary>
    [Test]
    public void The_dumps_are_copied_off_the_server_encrypted_and_checked()
    {
        var offsite = Service("db-backup-offsite");

        Assert.Multiple(() =>
        {
            Assert.That(offsite, Does.Match(@"image: rclone/rclone:\d+\.\d+\.\d+\n"), "the version is pinned");
            Assert.That(offsite, Does.Contain("- db-backups:/backups:ro\n"), "it must not be able to change or remove a dump");
            Assert.That(Regex.Count(offsite, @"(?m)^      - \S+:/"), Is.EqualTo(1), "it reaches no other volume");
            Assert.That(offsite, Does.Not.Contain("TSR_DB").And.Not.Contain("PGPASSWORD"), "it needs no way into the database");
            Assert.That(offsite, Does.Contain("RCLONE_CONFIG_OFFSITE_TYPE: crypt"), "a dump leaves the server only encrypted");
            Assert.That(offsite, Does.Match(@"timeout \S+ rclone copy /backups offsite: "), "copied through the encrypted remote, with a limit");
            Assert.That(offsite, Does.Match(@"timeout \S+ rclone cryptcheck /backups offsite: "), "a copy counts only after it was compared");
            Assert.That(offsite, Does.Not.Match(@"rclone (sync|move|delete|purge)"), "a dump lost here must not be removed there");
            Assert.That(offsite, Does.Contain("-mmin -"), "an old dump alone must not report success");
            Assert.That(offsite, Does.Contain("db-backup-offsite: OFF").And.Contain("db-backup-offsite: FAILED"));
        });
    }

    [TestCase("TSR_BACKUP_R2_ENDPOINT")]
    [TestCase("TSR_BACKUP_R2_BUCKET")]
    [TestCase("TSR_BACKUP_R2_KEY_ID")]
    [TestCase("TSR_BACKUP_R2_SECRET")]
    [TestCase("TSR_BACKUP_PASSWORD")]
    [TestCase("TSR_BACKUP_PING_URL")]
    public void A_missing_offsite_backup_setting_does_not_stop_the_stack(string name) =>
        Assert.That(Service("db-backup-offsite"), Does.Contain("${" + name + ":-}"));

    [Test]
    public void No_port_is_published() =>
        Assert.That(Stack, Does.Not.Match(@"(?m)^\s*ports\s*:"));

    [TestCaseSource(nameof(RequiredSettings))]
    public void Required_settings_fail_loudly(string name)
    {
        var uses = Reference().Matches(Stack).Where(m => m.Groups["name"].Value == name).Select(m => m.Groups["rest"].Value).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(uses, Is.Not.Empty, name + " is not used");
            Assert.That(uses, Has.All.StartsWith(":?"), name + " must be written ${" + name + ":?...} everywhere");
        });
    }

    [TestCaseSource(nameof(LongRunningServices))]
    public void Long_running_services_start_again(string service)
    {
        var block = Regex.Match(Stack, @"(?ms)^  " + Regex.Escape(service) + @":\n(?<body>.*?)(?=^  \S|\z)");

        Assert.Multiple(() =>
        {
            Assert.That(block.Success, Is.True, "no service " + service);
            Assert.That(block.Groups["body"].Value, Does.Contain("restart: unless-stopped"));
        });
    }
}
