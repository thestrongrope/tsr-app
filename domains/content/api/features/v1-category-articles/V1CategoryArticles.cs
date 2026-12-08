using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Content.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Features.V1CategoryArticles;

// Slice: GET /api/v1/taxonomies/categories/{slug}/articles -> one category and one page of its published articles, in the answer shape supported app builds read from today's website (shared/api/WebsiteV1.cs).
// Public: no caller, no permission. It reads content.categories and content.published_articles, which holds published articles only (a draft is never copied there).
// A port of tsr-web web/src/app/api/v1/taxonomies/categories/[slug]/articles/route.ts and getArticlesByCategory (= queryArticles, api/lib/article-service.ts); that code is the rule.
// The query and the article items are those of GET /api/v1/articles, in domain/PublishedArticleList.cs; what differs, quirks kept:
//   - the category is the one in the path, matched whole and exactly; an unknown one is a 404 NOT_FOUND "Category not found: <slug>". A category option in the query is ignored.
//   - the sort is never refused: the text before the first ":" is the field ("publishedDate" or "title"; any other leaves the newest-first order), the text between the first and second ":" the direction
//     ("desc" reverses, anything else, none too, is ascending).
//   - data is {category: {slug, title, description?}, articles: [...]}.
//   - Last-Modified is the newest change among the category's articles, not of all of them; a category with none gives now. (tsr-web also counts the category's drafts.)
// Contract: spec/api.yaml. Behaviour: spec/tests/v1-category-articles.hurl.

internal static class V1CategoryArticlesSlice
{
    private const int MaxAgeSeconds = 300;

    private const int StaleWhileRevalidateSeconds = 600;

    private const string NewestFirst = "publishedDate:desc";

    /// <summary>The category named in the path.</summary>
    internal sealed record Category(string Slug, string Title, string? Description);

    public static IEndpointRouteBuilder MapV1CategoryArticles(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/v1/taxonomies/categories/{slug}/articles", HandleAsync).WithV1Failures();
        return routes;
    }

    private static async Task<IResult> HandleAsync(string slug, HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var category = await FindAsync(source, slug, ct);
        if (category is null)
        {
            return WebsiteV1.Error(StatusCodes.Status404NotFound, WebsiteV1.NotFound, "Category not found: " + slug);
        }

        var parsed = PublishedArticleList.Parse(context.Request.Query);
        var request = parsed with { Category = slug, Sort = CanonicalSort(parsed.Sort) };
        var rows = await PublishedArticleList.QueryAsync(source, request, slug, ct);
        var total = rows[0].Total;
        return WebsiteV1.Ok(
            json => Write(json, category, rows),
            MaxAgeSeconds,
            StaleWhileRevalidateSeconds,
            new WebsiteV1.Pagination(total, request.Limit, request.Offset, HasMore: (long)request.Offset + request.Limit < total),
            rows[0].LastModified ?? clock.GetUtcNow());
    }

    private static async Task<Category?> FindAsync(NpgsqlDataSource source, string slug, CancellationToken ct)
    {
        var found = await source.ListAsync(
            $"""
                select slug as "Slug", title::text as "Title", description::text as "Description"
                from content.categories
                where slug = {slug}::text
                limit 1
                """,
            row => new Category(row.Text("Slug"), row.Text("Title"), row.TextOrNull("Description")),
            ct);
        return found.Count == 0 ? null : found[0];
    }

    /// <summary>tsr-web's <c>sort.split(':')</c> read as the four orders the shared query knows: an unknown field is the newest-first order, whatever the direction.</summary>
    internal static string CanonicalSort(string sort)
    {
        var parts = sort.Split(':');
        var descending = parts.Length > 1 && parts[1] == "desc";
        return parts[0] switch
        {
            "publishedDate" => descending ? "publishedDate:desc" : "publishedDate:asc",
            "title" => descending ? "title:desc" : "title:asc",
            _ => NewestFirst,
        };
    }

    private static void Write(Utf8JsonWriter json, Category category, List<PublishedArticleList.Row> rows)
    {
        json.WriteStartObject();
        json.WriteStartObject("category");
        json.WriteString("slug", category.Slug);
        json.WriteString("title", category.Title);
        if (category.Description is not null)
        {
            json.WriteString("description", category.Description);
        }

        json.WriteEndObject();
        json.WritePropertyName("articles");
        PublishedArticleList.WriteItems(json, rows.Where(row => row.Slug is not null).ToList());
        json.WriteEndObject();
    }
}
