using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using NUnit.Framework;
using Tsr.Content.Api;

namespace Tsr.Db.Tests;

/// <summary>
/// <c>GET /api/v1/taxonomies/categories/{slug}/articles</c>, the API in process over the synthetic set of db/synthetic/content (LIB-R38 to LIB-R42).
/// The rule is tsr-web's <c>web/src/app/api/v1/taxonomies/categories/[slug]/articles/route.ts</c> and <c>queryArticles</c>. Over HTTP: <c>v1-category-articles.hurl</c>.
/// </summary>
public sealed class V1CategoryArticlesTests
{
    private const string Practice = "/api/v1/taxonomies/categories/practice/articles";

    private WebApplicationFactory<Program> factory = null!;
    private HttpClient client = null!;

    [OneTimeSetUp]
    public async Task StartAsync()
    {
        factory = TestApi.Create();
        client = factory.CreateClient();
        await SyntheticContent.LoadAsync(factory);
    }

    [OneTimeTearDown]
    public void Stop()
    {
        client.Dispose();
        factory.Dispose();
    }

    private async Task<(HttpResponseMessage Response, JsonElement Body)> GetAsync(string url)
    {
        var response = await client.GetAsync(url);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (response, document.RootElement.Clone());
    }

    private async Task<HttpResponseMessage> GetWithAsync(string url, string header, string value)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation(header, value);
        return await client.SendAsync(request);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values) ? string.Join(", ", values) : string.Empty;

    private static string[] Slugs(JsonElement body) =>
        [.. body.GetProperty("data").GetProperty("articles").EnumerateArray().Select(item => item.GetProperty("slug").GetString()!)];

    [Test]
    public async Task A_category_answers_with_itself_and_its_published_articles_newest_first_in_the_v1_shape()
    {
        var (response, body) = await GetAsync(Practice);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body.EnumerateObject().Select(p => p.Name), Is.EqualTo((string[])["success", "data", "meta", "pagination"]));
        var data = body.GetProperty("data");
        Assert.That(data.EnumerateObject().Select(p => p.Name), Is.EqualTo((string[])["category", "articles"]));
        Assert.That(data.GetProperty("category").GetRawText(), Is.EqualTo("""{"slug":"practice","title":"Practice","description":"Everyday study routines"}"""));
        // The two drafts filed under "practice" or its children are never read.
        Assert.That(Slugs(body), Is.EqualTo((string[])["the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page"]));
        Assert.That(body.GetProperty("pagination").GetRawText(), Is.EqualTo("""{"total":3,"limit":20,"offset":0,"hasMore":false}"""));
        Assert.That(body.GetProperty("meta").GetProperty("cache").GetProperty("maxAge").GetInt32(), Is.EqualTo(300));
    }

    [Test]
    public async Task An_article_has_the_list_item_fields_in_the_order_of_the_article_list()
    {
        var (_, body) = await GetAsync(Practice + "?limit=1");

        Assert.That(body.GetProperty("data").GetProperty("articles")[0].GetRawText(), Does.StartWith("""{"id":0,"slug":"the-zorvath-timetable","title":"The Zorvath Timetable","excerpt":"""));
        Assert.That(body.GetProperty("data").GetProperty("articles")[0].GetRawText(), Does.EndWith(""","language":"en","readingTime":1}"""));
    }

    [Test]
    public async Task A_category_without_a_description_has_none_in_the_answer()
    {
        var (_, body) = await GetAsync("/api/v1/taxonomies/categories/note-taking/articles");

        Assert.That(body.GetProperty("data").GetProperty("category").GetRawText(), Is.EqualTo("""{"slug":"note-taking","title":"Note Taking"}"""));
        Assert.That(Slugs(body), Is.EqualTo((string[])["a-first-look-at-margin-notes", "building-a-weekly-summary-page"]));
    }

    [Test]
    public async Task The_cache_headers_are_those_of_the_article_list_and_last_modified_is_the_newest_change_in_the_category()
    {
        var (response, _) = await GetAsync("/api/v1/taxonomies/categories/note-taking/articles");

        Assert.That(Header(response, "Cache-Control"), Is.EqualTo("public, max-age=300, stale-while-revalidate=600"));
        Assert.That(Header(response, "ETag"), Does.Match("^\"[0-9a-f]{32}\"$"));
        Assert.That(Header(response, "Vary"), Is.EqualTo("Accept-Encoding"));
        Assert.That(Header(response, "Access-Control-Allow-Origin"), Is.EqualTo("*"));
        // Of the two published articles of the category, not of all (that is 1 Mar 2031) and not of the draft filed there.
        Assert.That(Header(response, "Last-Modified"), Is.EqualTo("Sun, 12 May 2024 09:00:00 GMT"));
    }

    [Test]
    public async Task A_matching_if_none_match_is_a_304_and_the_validators_are_those_of_this_category()
    {
        var (first, _) = await GetAsync(Practice);

        var same = await GetWithAsync(Practice, "If-None-Match", Header(first, "ETag"));
        var otherCategory = await GetWithAsync("/api/v1/taxonomies/categories/note-taking/articles", "If-None-Match", Header(first, "ETag"));
        var notNewer = await GetWithAsync("/api/v1/taxonomies/categories/note-taking/articles", "If-Modified-Since", "Sun, 12 May 2024 09:00:00 GMT");
        var older = await GetWithAsync("/api/v1/taxonomies/categories/note-taking/articles", "If-Modified-Since", "Sun, 12 May 2024 08:59:59 GMT");

        Assert.That(same.StatusCode, Is.EqualTo(HttpStatusCode.NotModified));
        Assert.That(otherCategory.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(notNewer.StatusCode, Is.EqualTo(HttpStatusCode.NotModified));
        Assert.That(older.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [TestCase("nothing-here")]
    [TestCase("Practice")]
    [TestCase("prac")]
    public async Task An_unknown_category_is_a_404_in_the_v1_error_shape_without_cache_headers(string slug)
    {
        var (response, body) = await GetAsync("/api/v1/taxonomies/categories/" + slug + "/articles");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(body.EnumerateObject().Select(p => p.Name), Is.EqualTo((string[])["success", "error", "meta"]));
        Assert.That(body.GetProperty("error").GetProperty("code").GetString(), Is.EqualTo("NOT_FOUND"));
        Assert.That(body.GetProperty("meta").GetProperty("cache").GetProperty("maxAge").GetInt32(), Is.Zero);
        Assert.That(Header(response, "ETag") + Header(response, "Cache-Control") + Header(response, "Last-Modified"), Is.Empty);
        Assert.That(Header(response, "Access-Control-Allow-Origin"), Is.EqualTo("*"));
    }

    [Test]
    public async Task The_404_names_the_slug_as_it_was_asked()
    {
        var (_, body) = await GetAsync("/api/v1/taxonomies/categories/no%20such/articles");

        Assert.That(body.GetProperty("error").GetProperty("message").GetString(), Is.EqualTo("Category not found: no such"));
    }

    [Test]
    public async Task A_child_category_lists_only_its_own_articles_and_a_parent_not_its_children_s()
    {
        var (_, body) = await GetAsync("/api/v1/taxonomies/categories/foundations/articles");

        Assert.That(Slugs(body), Is.EqualTo((string[])["finding-the-main-idea", "glossary-habits-for-new-terms"]));
    }

    [Test]
    public async Task Limit_and_offset_page_the_category_and_has_more_says_whether_a_next_page_exists()
    {
        var (_, first) = await GetAsync(Practice + "?limit=2");
        var (_, last) = await GetAsync(Practice + "?limit=2&offset=2");
        var (_, beyond) = await GetAsync(Practice + "?offset=50");

        Assert.That(Slugs(first), Is.EqualTo((string[])["the-zorvath-timetable", "drafting-questions-before-a-lesson"]));
        Assert.That(first.GetProperty("pagination").GetRawText(), Is.EqualTo("""{"total":3,"limit":2,"offset":0,"hasMore":true}"""));
        Assert.That(Slugs(last), Is.EqualTo((string[])["building-a-weekly-summary-page"]));
        Assert.That(last.GetProperty("pagination").GetRawText(), Is.EqualTo("""{"total":3,"limit":2,"offset":2,"hasMore":false}"""));
        Assert.That(Slugs(beyond), Is.Empty);
        Assert.That(beyond.GetProperty("pagination").GetRawText(), Is.EqualTo("""{"total":3,"limit":20,"offset":50,"hasMore":false}"""));
        Assert.That(beyond.GetProperty("data").GetProperty("category").GetProperty("slug").GetString(), Is.EqualTo("practice"));
    }

    // tsr-web parseIntParam: limit 1 to 100 and offset 0 or more, clamped, never refused; nothing readable is the default.
    [TestCase("limit=0", 1)]
    [TestCase("limit=-5", 1)]
    [TestCase("limit=500", 100)]
    [TestCase("limit=abc", 20)]
    [TestCase("limit=", 20)]
    public async Task A_limit_is_clamped_and_never_refused(string option, int expected)
    {
        var (response, body) = await GetAsync(Practice + "?" + option);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body.GetProperty("pagination").GetProperty("limit").GetInt32(), Is.EqualTo(expected));
    }

    [Test]
    public async Task A_negative_offset_is_zero()
    {
        var (_, body) = await GetAsync(Practice + "?offset=-4");

        Assert.That(body.GetProperty("pagination").GetProperty("offset").GetInt32(), Is.Zero);
        Assert.That(Slugs(body), Has.Length.EqualTo(3));
    }

    // The sort is not validated on this route: a field that is not known leaves the newest-first order, and any direction but "desc" is ascending.
    [TestCase("sort=publishedDate:asc", new[] { "building-a-weekly-summary-page", "drafting-questions-before-a-lesson", "the-zorvath-timetable" })]
    [TestCase("sort=publishedDate:desc", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    [TestCase("sort=publishedDate", new[] { "building-a-weekly-summary-page", "drafting-questions-before-a-lesson", "the-zorvath-timetable" })]
    [TestCase("sort=publishedDate:sideways", new[] { "building-a-weekly-summary-page", "drafting-questions-before-a-lesson", "the-zorvath-timetable" })]
    [TestCase("sort=title:asc", new[] { "building-a-weekly-summary-page", "drafting-questions-before-a-lesson", "the-zorvath-timetable" })]
    [TestCase("sort=title:desc", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    [TestCase("sort=title", new[] { "building-a-weekly-summary-page", "drafting-questions-before-a-lesson", "the-zorvath-timetable" })]
    [TestCase("sort=views:asc", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    [TestCase("sort=views:desc", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    [TestCase("sort=nonsense", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    [TestCase("sort=", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    [TestCase("sort=Title:asc", new[] { "the-zorvath-timetable", "drafting-questions-before-a-lesson", "building-a-weekly-summary-page" })]
    public async Task The_sort_is_read_as_tsr_web_reads_it_and_never_refused(string option, string[] expected)
    {
        var (response, body) = await GetAsync(Practice + "?" + option);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Slugs(body), Is.EqualTo(expected));
    }

    [Test]
    public async Task The_filters_q_tag_and_locale_apply_inside_the_category_and_a_category_option_is_ignored()
    {
        var (_, byQ) = await GetAsync(Practice + "?q=zorvath");
        var (_, byTag) = await GetAsync(Practice + "?tag=Summaries");
        var (_, byLocale) = await GetAsync("/api/v1/taxonomies/categories/history/articles?locale=ur");
        var (_, noneInCategory) = await GetAsync(Practice + "?locale=ur");
        var (_, otherCategory) = await GetAsync(Practice + "?category=foundations");

        Assert.That(Slugs(byQ), Is.EqualTo((string[])["the-zorvath-timetable", "drafting-questions-before-a-lesson"]));
        Assert.That(Slugs(byTag), Is.EqualTo((string[])["building-a-weekly-summary-page"]));
        Assert.That(Slugs(byLocale), Is.EqualTo((string[])["weekly-study-plan-right-to-left"]));
        Assert.That(Slugs(noneInCategory), Is.Empty);
        Assert.That(Slugs(otherCategory), Has.Length.EqualTo(3));
    }

    [TestCase("q=%00")]
    [TestCase("tag=%00")]
    [TestCase("locale=%00")]
    public async Task A_nul_in_a_filter_value_matches_nothing_in_a_known_category(string filter)
    {
        var (response, body) = await GetAsync(Practice + "?" + filter);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Slugs(body), Is.Empty);
        Assert.That(body.GetProperty("pagination").GetRawText(), Is.EqualTo("""{"total":0,"limit":20,"offset":0,"hasMore":false}"""));
    }

    [Test]
    public async Task A_category_that_has_no_published_article_answers_empty_with_last_modified_now()
    {
        await TestDatabase.ExecuteAsync("insert into content.categories (slug, title, sort_order) values ('empty-probe', 'Empty Probe', 99)");
        try
        {
            var before = DateTimeOffset.UtcNow.AddSeconds(-2);

            var (response, body) = await GetAsync("/api/v1/taxonomies/categories/empty-probe/articles");

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(Slugs(body), Is.Empty);
            Assert.That(body.GetProperty("pagination").GetRawText(), Is.EqualTo("""{"total":0,"limit":20,"offset":0,"hasMore":false}"""));
            var modified = DateTimeOffset.Parse(Header(response, "Last-Modified"), System.Globalization.CultureInfo.InvariantCulture);
            Assert.That(modified, Is.InRange(before, DateTimeOffset.UtcNow.AddSeconds(1)));
        }
        finally
        {
            await TestDatabase.ExecuteAsync("delete from content.categories where slug = 'empty-probe'");
        }
    }
}
