using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Npgsql;
using Tsr.Shared.Api;

namespace Tsr.Content.Api.Domain;

// The query behind the website's article lists, used by GET /api/v1/articles (features/v1-articles) and by GET /api/v1/taxonomies/categories/{slug}/articles (features/v1-category-articles).
// It reads content.published_articles, which holds published articles only (a draft is never copied there).
// A port of tsr-web queryArticles (api/lib/article-service.ts); that code is the rule, quirks kept:
//   - limit and offset are clamped, never refused; an empty option is no option; unknown options are ignored.
//   - category, tag and locale match one whole value exactly, case and all; q is a substring of the title, the excerpt or one tag, whatever its case.
//   - a category, tag, locale or q holding a NUL matches nothing (tsr-web compares in memory; PostgreSQL would refuse the value, so it is never sent).
//   - ties keep tsr-web's base order, newest first (its sort is stable over that list), in both directions of the title order; equal dates go by slug.
// Title order is ICU's ("en-x-icu"), the collation behind JavaScript's localeCompare. The fields of an item: ArticleListItem.cs.

internal static class PublishedArticleList
{
    public const int DefaultLimit = 20;

    /// <summary>Bound on one answer (MUST 2).</summary>
    public const int MaxLimit = 100;

    public const string DefaultSort = "publishedDate:desc";

    /// <summary>
    /// One row a page item, in page order. The count of every match and the newest change of the articles <see cref="QueryAsync"/> was asked about ride on each row, read in the same statement as the page.
    /// A page past the end still gives one row, with no <see cref="Slug"/>.
    /// </summary>
    internal sealed record Row(
        int Total,
        DateTimeOffset? LastModified,
        string? Slug,
        int? LegacyId,
        string? Title,
        string? Excerpt,
        string? PublishedDateText,
        string? ModifiedDateText,
        string? Author,
        string[]? Categories,
        string[]? Tags,
        string? Language);

    /// <summary>What one request asks, read from its query. A filter that is null is not asked.</summary>
    internal sealed record Request(int Limit, int Offset, string Sort, string? Category, string? Tag, string? Locale, string? Q)
    {
        /// <summary>PostgreSQL text cannot hold a NUL, so a filter value with one matches no article; such a value is never sent to the database.</summary>
        public bool MatchesNothing => HasNul(Category) || HasNul(Tag) || HasNul(Locale) || HasNul(Q);

        private static bool HasNul(string? value) => value is not null && value.Contains('\0');
    }

    public static Request Parse(IQueryCollection query) => new(
        Limit: WebsiteV1.IntParam(First(query, "limit"), DefaultLimit, 1, MaxLimit),
        Offset: WebsiteV1.IntParam(First(query, "offset"), 0, 0),
        Sort: First(query, "sort") ?? DefaultSort,
        Category: First(query, "category"),
        Tag: First(query, "tag"),
        Locale: First(query, "locale"),
        Q: First(query, "q"));

    /// <summary>
    /// The page and what rides on it (<see cref="Row"/>): always at least one row. With a filter that matches nothing no filter value is sent, and no article is read as matched.
    /// <paramref name="lastModifiedCategory"/> null: <see cref="Row.LastModified"/> is the newest change of all published articles; a slug: of the articles filed under it.
    /// </summary>
    public static Task<List<Row>> QueryAsync(NpgsqlDataSource source, Request request, string? lastModifiedCategory, CancellationToken ct)
    {
        var nothing = request.MatchesNothing;
        var category = nothing ? null : request.Category;
        var tag = nothing ? null : request.Tag;
        var locale = nothing ? null : request.Locale;
        var q = nothing ? null : request.Q;
        var sort = request.Sort;
        var limit = request.Limit;
        var offset = request.Offset;
        return source.ListAsync(
            $"""
                with matched as (
                    select slug, legacy_id, title::text as title, excerpt::text as excerpt, published_at, published_date_text::text as published_date_text,
                           modified_date_text::text as modified_date_text, author::text as author, categories, tags, language::text as language
                    from content.published_articles
                    where not {nothing}
                      and ({category}::text is null or categories @> array[{category}::text])
                      and ({tag}::text is null or tags @> array[{tag}::text])
                      and ({locale}::text is null or language::text = {locale}::text)
                      and ({q}::text is null
                           or strpos(lower(title::text), lower({q}::text)) > 0
                           or strpos(lower(coalesce(excerpt::text, '')), lower({q}::text)) > 0
                           or exists (select 1 from unnest(tags) as one_tag where strpos(lower(one_tag), lower({q}::text)) > 0))
                ),
                page as (
                    select matched.*, row_number() over (
                        order by case when {sort}::text = 'publishedDate:asc' then published_at end asc,
                                 case when {sort}::text = 'title:asc' then title collate "en-x-icu" end asc,
                                 case when {sort}::text = 'title:desc' then title collate "en-x-icu" end desc,
                                 published_at desc,
                                 slug asc) as position
                    from matched
                    order by position
                    limit {limit} offset {offset}
                )
                select (select count(*) from matched)::int as "Total",
                       (select max(coalesce(modified_at, published_at)) from content.published_articles
                        where {lastModifiedCategory}::text is null or categories @> array[{lastModifiedCategory}::text]) as "LastModified",
                       page.slug as "Slug", page.legacy_id as "LegacyId", page.title as "Title", page.excerpt as "Excerpt",
                       page.published_date_text as "PublishedDateText", page.modified_date_text as "ModifiedDateText", page.author as "Author",
                       page.categories as "Categories", page.tags as "Tags", page.language as "Language"
                from (select 1) as always
                left join page on true
                order by page.position
                """,
            Read,
            ct);
    }

    /// <summary>The items of the page as a JSON array: the rows that hold an article (the empty row of a page past the end is left out).</summary>
    public static void WriteItems(Utf8JsonWriter json, List<Row> rows)
    {
        json.WriteStartArray();
        foreach (var row in rows.Where(row => row.Slug is not null))
        {
            ListItem(row).Write(json);
        }

        json.WriteEndArray();
    }

    /// <summary>URLSearchParams.get with tsr-web's <c>|| undefined</c>: the first value of the name; an empty one is no value.</summary>
    private static string? First(IQueryCollection query, string name) =>
        query.TryGetValue(name, out var values) && values.Count > 0 && !string.IsNullOrEmpty(values[0]) ? values[0] : null;

    private static Row Read(DbRow row) => new(
        row.Int("Total"),
        row.InstantOrNull("LastModified"),
        row.TextOrNull("Slug"),
        row.IntOrNull("LegacyId"),
        row.TextOrNull("Title"),
        row.TextOrNull("Excerpt"),
        row.TextOrNull("PublishedDateText"),
        row.TextOrNull("ModifiedDateText"),
        row.TextOrNull("Author"),
        row.TextArrayOrNull("Categories"),
        row.TextArrayOrNull("Tags"),
        row.TextOrNull("Language"));

    /// <summary>A row of the page (never the empty row of a page past the end, so its columns are filled).</summary>
    private static ArticleListItem ListItem(Row row) => new(
        row.Slug!,
        row.LegacyId,
        row.Title!,
        row.Excerpt,
        row.PublishedDateText!,
        row.ModifiedDateText,
        row.Author!,
        row.Categories ?? [],
        row.Tags ?? [],
        row.Language!);
}
