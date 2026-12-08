using Tsr.Host.Site;
using Tsr.Shared.Site;

// Composition root of the static site: which domain site modules to build, from which API, into
// which folder. Usage: dotnet run --project hosts/site [outDir]  (default build/site).
// TSR_BASE_URL picks the API (default: the synthetic test stack's gateway, never the dev stack, which may hold
// real data). TSR_SITE_NO_CRAWL=true adds a robots.txt
// that keeps crawlers out (the production stack sets it). TSR_SITE_GA_ID is the Google Analytics measurement ID written into
// every page; empty (the default) writes no tag. TSR_SITE_CANONICAL_BASE is the https origin of each page's canonical address;
// empty (the default) writes none. Any failure exits non-zero and leaves no claim
// of a finished site.

var outDir = args.Length > 0 ? args[0] : Path.Combine("build", "site");
var baseUrl = new Uri(Environment.GetEnvironmentVariable("TSR_BASE_URL") ?? "http://localhost:8089");

using var http = new HttpClient { BaseAddress = baseUrl, Timeout = TimeSpan.FromSeconds(10) };
using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
var api = new SiteApi(http);

try
{
    var count = await SiteBuilder.BuildAsync(SiteModules.All, api, outDir, Environment.GetEnvironmentVariable("TSR_SITE_NO_CRAWL"),
        Environment.GetEnvironmentVariable("TSR_SITE_GA_ID"), Environment.GetEnvironmentVariable("TSR_SITE_CANONICAL_BASE"), cancel.Token);
    Console.WriteLine($"site: {count} pages from {baseUrl} written to {Path.GetFullPath(outDir)}");
    return 0;
}
catch (Exception e) when (e is SiteBuildException or HttpRequestException or TaskCanceledException)
{
    await Console.Error.WriteLineAsync("site: build failed: " + e.Message);
    return 1;
}
