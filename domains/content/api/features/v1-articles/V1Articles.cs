using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Npgsql;
using Tsr.Content.Api.Domain;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Features.V1Articles;

// Slice: GET /api/v1/articles -> one page of the published articles, in the answer shape supported app builds read from today's website (shared/api/WebsiteV1.cs).
// Public: no caller, no permission. It reads content.published_articles, which holds published articles only (a draft is never copied there).
// A port of tsr-web web/src/app/api/v1/articles/route.ts; the query, its quirks and the items are domain/PublishedArticleList.cs (shared with features/v1-category-articles), that code is the rule.
// What this route adds: only an unknown sort is refused (400); every item's readingTime is 1 (domain/ArticleListItem.cs).
// Contract: spec/api.yaml. Behaviour: spec/tests/v1-articles.hurl.

internal static class V1ArticlesSlice
{
    private const int MaxAgeSeconds = 300;

    private const int StaleWhileRevalidateSeconds = 600;

    private static readonly string[] ValidSorts = ["publishedDate:asc", "publishedDate:desc", "title:asc", "title:desc"];

    public static IEndpointRouteBuilder MapV1Articles(this IEndpointRouteBuilder routes)
    {
        routes.MapGet("/api/v1/articles", HandleAsync).WithV1Failures();
        return routes;
    }

    private static async Task<IResult> HandleAsync(HttpContext context, NpgsqlDataSource source, TimeProvider clock, CancellationToken ct)
    {
        var request = PublishedArticleList.Parse(context.Request.Query);
        if (!ValidSorts.Contains(request.Sort, StringComparer.Ordinal))
        {
            return WebsiteV1.Error(StatusCodes.Status400BadRequest, WebsiteV1.ValidationError, "Invalid sort parameter. Valid options: " + string.Join(", ", ValidSorts));
        }

        var rows = await PublishedArticleList.QueryAsync(source, request, lastModifiedCategory: null, ct);
        return Answer(rows, request, clock);
    }

    private static IResult Answer(List<PublishedArticleList.Row> rows, PublishedArticleList.Request request, TimeProvider clock)
    {
        var total = rows[0].Total;
        return WebsiteV1.Ok(
            json => PublishedArticleList.WriteItems(json, rows),
            MaxAgeSeconds,
            StaleWhileRevalidateSeconds,
            new WebsiteV1.Pagination(total, request.Limit, request.Offset, HasMore: (long)request.Offset + request.Limit < total),
            // tsr-web getLastModifiedDate: with no article at all, now.
            rows[0].LastModified ?? clock.GetUtcNow());
    }
}
