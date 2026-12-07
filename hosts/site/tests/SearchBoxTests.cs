using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Tsr.Content.Site;
using Tsr.Shared.Site;

namespace Tsr.Host.Site.Tests;

/// <summary>
/// The search boxes of the article list and the Lectures page (SITE-R60 to R67, LEC-R11 to R15): the markup the script acts on.
/// The box, the status lines and the result templates are written for the script and hidden, so a reader without script sees the
/// list as before. What the script sends and writes is tested in hosts/site/tests/js.
/// </summary>
public sealed partial class SearchBoxTests
{
    private const string Hidden = @"(^|\s)hidden(\s|$|=|>)";

    private static readonly string[] ArticleStatusMarkers = ["data-search-loading", "data-search-error", "data-search-found", "data-search-results"];
    private static readonly string[] ArticleSlots = ["categories", "title", "excerpt", "relevance"];
    private static readonly string[] LectureTemplates = ["data-lecture-result", "data-lecture-moment", "data-lecture-chapter"];
    private static readonly string[] LectureStatusMarkers = ["data-lecture-search-box", "data-search-loading", "data-search-error", "data-search-none", "data-search-results"];

    private static async Task<string> ArticlesAsync()
    {
        var api = FakeApi.Healthy();
        var pages = await SiteBuilder.CollectAsync(SiteModules.All, api, CancellationToken.None);
        return await SiteBuilder.RenderAsync(pages.Single(p => p.Path == "/articles/"), await ContentSite.MenuAsync(api, CancellationToken.None));
    }

    private static async Task<string> LecturesAsync()
    {
        var pages = await SiteBuilder.CollectAsync(SiteModules.All, FakeApi.Healthy(), CancellationToken.None);
        return await SiteBuilder.RenderAsync(pages.Single(p => p.Path == "/lectures/"), []);
    }

    /// <summary>The first element whose opening tag holds the marker, from that tag to the end of its own closing tag.</summary>
    private static string Element(string html, string tag, string marker)
    {
        var start = Regex.Match(html, "<" + tag + @"\b[^>]*" + Regex.Escape(marker) + @"[^>]*>");
        Assert.That(start.Success, Is.True, $"no <{tag}> with {marker}");
        var depth = 0;
        foreach (Match token in Regex.Matches(html[start.Index..], "</?" + tag + @"\b[^>]*>"))
        {
            depth += token.Value.StartsWith("</", StringComparison.Ordinal) ? -1 : 1;
            if (depth == 0)
            {
                return html.Substring(start.Index, token.Index + token.Length);
            }
        }

        throw new AssertionException($"<{tag}> with {marker} is not closed");
    }

    private static JsonElement ArticleTexts(string html)
    {
        var json = WebUtility.HtmlDecode(Regex.Match(html, @"\sdata-article-filters=""(?<json>[^""]*)""").Groups["json"].Value);
        return JsonElement.Parse(json).GetProperty("texts");
    }

    [Test]
    public async Task TC_SITE_R60_03_The_article_list_has_a_hidden_search_box_that_a_plain_get_form_sends_to_the_list()
    {
        var html = await ArticlesAsync();
        var box = Element(html, "div", "data-search-box");

        Assert.Multiple(() =>
        {
            Assert.That(box, Does.Match(Hidden), "the box is revealed by the script only");
            Assert.That(box, Does.Contain("<form action=\"/articles/\" method=\"get\""));
            Assert.That(box, Does.Contain("data-article-search"), "the script that trims the text and leaves out an empty q");
            Assert.That(box, Does.Match(@"<input type=""text"" name=""q"" placeholder=""Search articles\.\.\."" aria-label=""Search articles"""));
            Assert.That(box, Does.Match(@"<button type=""button"" data-search-clear[^>]*hidden"));
            Assert.That(html.IndexOf("data-search-box", StringComparison.Ordinal), Is.LessThan(html.IndexOf("data-filter-heading", StringComparison.Ordinal)), "the box is above the heading, as on the present site");
        });
    }

    [Test]
    public async Task TC_SITE_R60_04_Without_script_the_article_list_is_written_whole_and_nothing_of_a_search_shows()
    {
        var html = await ArticlesAsync();

        Assert.Multiple(() =>
        {
            Assert.That(Element(html, "div", "data-article-cards"), Does.Not.Match(Hidden));
            foreach (var marker in ArticleStatusMarkers)
            {
                Assert.That(Regex.Match(html, @"<(div|p)\b[^>]*" + marker + @"[^>]*>").Value, Does.Match(Hidden), marker + " is written hidden");
            }

            Assert.That(html, Does.Not.Contain("/api/v1/search"), "the address of the route is the script's");
        });
    }

    [Test]
    public async Task TC_SITE_R61_03_An_article_result_is_a_template_with_slots_and_no_address_so_the_script_writes_text_into_it()
    {
        var html = await ArticlesAsync();
        var template = Element(html, "template", "data-article-result");

        Assert.Multiple(() =>
        {
            Assert.That(template, Does.Contain("data-result-card"));
            foreach (var slot in ArticleSlots)
            {
                Assert.That(template, Does.Contain($"data-slot=\"{slot}\""), slot);
            }

            Assert.That(template, Does.Contain("data-badge-class=\""));
            Assert.That(template, Does.Not.Contain("href=\"/articles/"), "no card for the filters' cards counter to find");
            Assert.That(template, Does.Not.Contain("data-categories"));
        });
    }

    [Test]
    public async Task TC_SITE_R63_02_The_article_list_holds_every_sentence_of_a_search_in_the_page_data()
    {
        var texts = ArticleTexts(await ArticlesAsync());

        Assert.Multiple(() =>
        {
            Assert.That(texts.GetProperty("searching").GetString(), Is.EqualTo("Searching..."));
            Assert.That(texts.GetProperty("found").GetString(), Is.EqualTo("Found {count} results using {engine} search"));
            Assert.That(texts.GetProperty("noneForQuery").GetString(), Is.EqualTo(" for \"{query}\""));
            Assert.That(texts.GetProperty("hintQuery").GetString(), Is.EqualTo("Try adjusting your search terms"));
            Assert.That(texts.GetProperty("relevance").GetString(), Is.EqualTo("Relevance: {score}"));
            Assert.That(texts.GetProperty("searchFailed").GetString(), Is.EqualTo("Search is not available right now, so all the articles are shown. Please try again in a moment."));
        });
    }

    [Test]
    public async Task TC_LEC_R11_02_The_lectures_page_has_a_hidden_search_box_with_the_present_sites_words()
    {
        var html = await LecturesAsync();
        var box = Element(html, "div", "data-lecture-search-box");

        Assert.Multiple(() =>
        {
            Assert.That(box, Does.Match(Hidden));
            Assert.That(box, Does.Match(@"<input type=""text"" name=""q"" placeholder=""Search lectures — topics, names, questions…"" aria-label=""Search lectures"""));
            Assert.That(html, Does.Contain("Search across our library of lectures"));
            Assert.That(html.IndexOf("data-lecture-search-box", StringComparison.Ordinal), Is.LessThan(html.IndexOf("data-lecture-filter", StringComparison.Ordinal)));
        });
    }

    [Test]
    public async Task TC_LEC_R12_03_The_lectures_page_holds_every_sentence_of_a_search_and_its_result_templates()
    {
        var html = await LecturesAsync();
        var main = WebUtility.HtmlDecode(Regex.Match(html, @"<main\b[^>]*data-lectures[^>]*>").Value);

        Assert.Multiple(() =>
        {
            Assert.That(main, Does.Contain("data-text-searching=\"Searching…\""));
            Assert.That(main, Does.Contain("data-text-none-title=\"No lectures found for “{query}”\""));
            Assert.That(main, Does.Contain("data-text-none-hint=\"Try different or broader terms.\""));
            Assert.That(main, Does.Contain("data-text-top=\"Showing top {count}\""));
            Assert.That(main, Does.Contain("data-text-one=\"1 result\""));
            Assert.That(main, Does.Contain("data-text-many=\"{count} results\""));
            Assert.That(main, Does.Contain("data-text-loading-more=\"Loading…\""));
            Assert.That(main, Does.Contain("data-text-chapters-one=\"1 chapter\""));
            Assert.That(main, Does.Contain("data-text-chapters-many=\"{count} chapters\""));
            Assert.That(main, Does.Contain("data-text-failed=\""));
            foreach (var template in LectureTemplates)
            {
                Assert.That(Element(html, "template", template), Does.Not.Contain("href=\"http"), template + " has no address of its own");
            }

            Assert.That(Element(html, "template", "data-lecture-result"), Does.Not.Contain("data-language"), "the lecture count of the page and the cards of the tests do not see it");
        });
    }

    [Test]
    public async Task TC_LEC_R13_01_Without_script_the_lectures_page_still_shows_its_list_and_no_search_control_or_status()
    {
        var html = await LecturesAsync();

        Assert.Multiple(() =>
        {
            foreach (var marker in LectureStatusMarkers)
            {
                Assert.That(Element(html, "div", marker), Does.Match(Hidden), marker + " is written hidden");
            }

            Assert.That(html, Does.Contain("data-lecture-more"));
            Assert.That(html, Does.Not.Contain("/api/v1/lectures/search"));
        });
    }

    [Test]
    public async Task TC_LEC_R14_01_The_page_title_and_description_are_the_present_sites_with_their_search_words()
    {
        var pages = await SiteBuilder.CollectAsync(SiteModules.All, FakeApi.Healthy(), CancellationToken.None);
        var page = pages.Single(p => p.Path == "/lectures/");

        Assert.That(page.Description, Is.EqualTo("Search the TSR lecture library by topic, name, or question. Jump straight to the relevant chapter on YouTube."));
    }

    [Test]
    public async Task TC_LEC_R15_01_The_home_page_lecture_form_sends_q_to_the_lectures_page_which_reads_it()
    {
        var pages = await SiteBuilder.CollectAsync(SiteModules.All, FakeApi.Healthy(), CancellationToken.None);
        var html = await SiteBuilder.RenderAsync(pages.Single(p => p.Path == "/"), []);

        Assert.That(html, Does.Match(@"<form action=""/lectures"" method=""get"""));
    }
}
