# GET /api/v1/taxonomies/categories/{slug}/articles contract: one category and a page of its published articles, in the answer shape of today's website.
# Public: no sign-in. Data: the synthetic content files of db/synthetic/content (its README.md maps them to these cases): "practice" holds 3 published articles (and 1 draft, never read).
# Cases: TC-LIB-R38-01 to R42-01 of domains/content/capabilities/library-reads.md.
# Variable: base_url. Run through tools/contract-website.sh test, which first waits for the content to be loaded.

# 1. TC-LIB-R38-01, R42-01: no sign-in; the category, then its published articles newest first, with the list's headers
GET {{base_url}}/api/v1/taxonomies/categories/practice/articles
HTTP 200
[Captures]
etag: header "ETag"
[Asserts]
header "Content-Type" == "application/json"
header "Cache-Control" == "public, max-age=300, stale-while-revalidate=600"
header "ETag" matches /^"[0-9a-f]{32}"$/
header "Last-Modified" == "Tue, 01 Jul 2025 13:30:00 GMT"
header "Access-Control-Allow-Origin" == "*"
header "X-Content-Type-Options" == "nosniff"
jsonpath "$.success" == true
jsonpath "$.meta.version" == "1.0"
jsonpath "$.meta.cache.maxAge" == 300
jsonpath "$.data.category.slug" == "practice"
jsonpath "$.data.category.title" == "Practice"
jsonpath "$.data.category.description" == "Everyday study routines"
jsonpath "$.data.articles" count == 3
jsonpath "$.data.articles[0].slug" == "the-zorvath-timetable"
jsonpath "$.data.articles[1].slug" == "drafting-questions-before-a-lesson"
jsonpath "$.data.articles[2].slug" == "building-a-weekly-summary-page"
jsonpath "$.data.articles[0].id" == 0
jsonpath "$.data.articles[0].title" == "The Zorvath Timetable"
jsonpath "$.data.articles[0].publishedDate" == "2025-06-30T13:30:00.482913"
jsonpath "$.data.articles[0].language" == "en"
jsonpath "$.data.articles[0].readingTime" == 1
jsonpath "$.data.articles[0].categories" isCollection
jsonpath "$.data.articles[0].tags" isCollection
jsonpath "$.pagination.total" == 3
jsonpath "$.pagination.limit" == 20
jsonpath "$.pagination.offset" == 0
jsonpath "$.pagination.hasMore" == false

# 2. TC-LIB-R42-01: the same ETag is a 304 with no body
GET {{base_url}}/api/v1/taxonomies/categories/practice/articles
If-None-Match: {{etag}}
HTTP 304

# 3. TC-LIB-R38-01, R42-01: a category without a description has none in the answer, and its Last-Modified is its own
GET {{base_url}}/api/v1/taxonomies/categories/note-taking/articles
HTTP 200
[Asserts]
header "Last-Modified" == "Sun, 12 May 2024 09:00:00 GMT"
jsonpath "$.data.category.title" == "Note Taking"
jsonpath "$.data.category.description" not exists
jsonpath "$.data.articles" count == 2
jsonpath "$.data.articles[0].slug" == "a-first-look-at-margin-notes"
jsonpath "$.data.articles[1].slug" == "building-a-weekly-summary-page"

# 4. TC-LIB-R38-01: limit and offset page it, and hasMore says whether another page follows
GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?limit=2
HTTP 200
[Asserts]
jsonpath "$.data.articles" count == 2
jsonpath "$.data.articles[1].slug" == "drafting-questions-before-a-lesson"
jsonpath "$.pagination.limit" == 2
jsonpath "$.pagination.hasMore" == true

GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?limit=2&offset=2
HTTP 200
[Asserts]
jsonpath "$.data.articles" count == 1
jsonpath "$.data.articles[0].slug" == "building-a-weekly-summary-page"
jsonpath "$.pagination.offset" == 2
jsonpath "$.pagination.hasMore" == false

# 5. TC-LIB-R39-01, R40-01: filters inside the category; the sort is never refused
GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?tag=Summaries
HTTP 200
[Asserts]
jsonpath "$.data.articles" count == 1
jsonpath "$.data.articles[0].slug" == "building-a-weekly-summary-page"

GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?sort=publishedDate:asc
HTTP 200
[Asserts]
jsonpath "$.data.articles[0].slug" == "building-a-weekly-summary-page"
jsonpath "$.data.articles[2].slug" == "the-zorvath-timetable"

GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?sort=views:asc
HTTP 200
[Asserts]
jsonpath "$.data.articles[0].slug" == "the-zorvath-timetable"

# 6. TC-LIB-R38-01: a bad number is clamped or defaulted, never refused
GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?limit=500&offset=-4
HTTP 200
[Asserts]
jsonpath "$.pagination.limit" == 100
jsonpath "$.pagination.offset" == 0

GET {{base_url}}/api/v1/taxonomies/categories/practice/articles?limit=abc
HTTP 200
[Asserts]
jsonpath "$.pagination.limit" == 20

# 7. TC-LIB-R41-01: an unknown category is a 404 in the v1 error shape, with no cache headers
GET {{base_url}}/api/v1/taxonomies/categories/no-such-category/articles
HTTP 404
[Asserts]
header "ETag" not exists
header "Cache-Control" not exists
header "Access-Control-Allow-Origin" == "*"
jsonpath "$.success" == false
jsonpath "$.error.code" == "NOT_FOUND"
jsonpath "$.error.message" == "Category not found: no-such-category"
jsonpath "$.meta.cache.maxAge" == 0
jsonpath "$.data" not exists

# 8. TC-LIB-R41-01: a slug is matched whole and exactly, case too
GET {{base_url}}/api/v1/taxonomies/categories/Practice/articles
HTTP 404
[Asserts]
jsonpath "$.error.code" == "NOT_FOUND"
