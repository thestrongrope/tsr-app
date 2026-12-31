# domains/content/

Quran, recitation, articles, lectures, books. **Status: partial (2026-11-13).** Built: the app's Library reads (six public
routes under `/api/v1/`, the `content-refresh` worker; capability `capabilities/library-reads.md`), `GET /holy-quran`,
the event calendar (`GET /calendar`, the `event-calendar-import` worker; capability `capabilities/event-calendar.md`),
the video guides (`GET /video-guides`; capability `capabilities/video-guides.md`),
and the stub `GET /articles`, which nothing reads any more (the static site reads the `/api/v1/` routes; removing the stub is a separate change). Lectures, books and search of the
content are planned (`domains/CLAUDE.md`).

## Status

| Slice | Route | State |
|---|---|---|
| `v1-articles` | `GET /api/v1/articles` | built; public; the list of published articles |
| `v1-article` | `GET /api/v1/articles/{slug}` | built; public; one article as HTML with five related |
| `v1-categories` | `GET /api/v1/taxonomies/categories` | built; public; the tree with counts |
| `v1-category-articles` | `GET /api/v1/taxonomies/categories/{slug}/articles` | built (8 Dec 2026); public; one category and a page of its articles; the query and items of `domain/PublishedArticleList.cs` |
| `v1-tags` | `GET /api/v1/taxonomies/tags` | built; public; tags by use |
| `v1-publications` | `GET /api/v1/publications` | built; public; the publications with their links |
| `v1-videos` | `GET /api/v1/youtube` | built; public; the channel's latest videos, kept in memory, the last list also saved |
| `holy-quran` | `GET /holy-quran` | built; sign-in only |
| `calendar` | `GET /calendar` | built; sign-in only; the last accepted event calendar, the same for every member |
| `video-guides` | `GET /video-guides` | built; sign-in only; the guides of `api/video-guides.json` meant for the caller's groups |
| `list-published-articles` | `GET /articles` | stub (site spike); public; reads `content.articles` |

**The stub is separate from the Library reads.** `GET /articles` and its table `content.articles` (seeded rows, the
published rule of `spec/glossary.md` by `published_at`) still exist and share nothing with the `/api/v1/` routes, which
read `published_articles`, `categories` and `publications`. Do not join the two or move rows between them.

## Dependencies

`access` only (`ContentModule.Dependencies`): `GET /video-guides` asks `Permissions` for the caller's role and class scopes. The public reads
have no caller, and `GET /holy-quran` and `GET /calendar` need only a sign-in.

## Public reads (rule 4 of `domains/CLAUDE.md`)

Each is marked `security: []` in `spec/api.yaml`. Why each is public, and why its query returns only public data:

| Route | Why public | Only published data because |
|---|---|---|
| `GET /api/v1/articles` | guests browse the Library; the app sends no sign-in | it reads `content.published_articles`, where the refresh never copies a draft |
| `GET /api/v1/articles/{slug}` | the same; article links are shared | the same table, the related articles too; a draft's slug is an unknown slug (404) |
| `GET /api/v1/taxonomies/categories` | the same | categories are public; the counts are over `published_articles` |
| `GET /api/v1/taxonomies/tags` | the same | tags and counts come from `published_articles` only |
| `GET /api/v1/publications` | the same | it reads `content.publications`, the entries of the public publications page that have a link |
| `GET /api/v1/youtube` | the same; the home screen shows it to guests | it sends what the channel's public feed lists, now or as saved in `content.latest_videos` |
| `GET /articles` (stub) | it was the site spike's list; no reader today | the published rule is in the query of `ListPublishedArticles` |

The `/api/v1/` Library routes answer in the website's shape, `{success, data, meta, pagination}`, and fail as
`{success: false, error: {code, message}, meta}` (`shared/api/WebsiteV1.cs`): the named exception to the `{"detail"}` rule
(root `CLAUDE.md` rule 7). Map a new one in its own slice with `routes.MapGet(pattern, HandleAsync).WithV1Failures()` (see `api/features/v1-tags/V1Tags.cs`), so an unexpected failure is answered in that shape too. `db/tests/V1FailureTests.cs` fails when a `/api/v1/` endpoint lacks it.

## The worker: `content-refresh`, and the job `content-load`

Production runs no timer: the one-off job `content-load` (the API image with `--load-content`, `ContentModule.LoadContentAsync`) runs one tick at each deploy over the content baked into the image at `/var/tsr/content`, logs a kept set as an error and exits 1 (Docker retries five times; `site-build` waits for it). The worker below is for the dev and test stacks.

`api/workers/ContentRefreshWorker.cs`, run only in the mode `--workers` with `content-refresh` in `TSR_WORKERS`: one
refresh at start, then every 5 minutes. A tick (`api/domain/ContentRefresh.cs`) reads the directory `TSR_CONTENT_DIR`
(`articles/*.md`, `categories/*.md`, `pages/tsr-publications.md`; never `downloads/`), keeps only articles whose `status` is `publish` or
`published`, and replaces `published_articles`, `categories` and `publications` in one transaction. Nothing is written
when the set's hash equals the last one. A read that fails, finds no published article, or finds fewer than half of the
last count keeps the last set, writes the cause (cut to 200 characters) and the time to `content.refresh_state`, and logs one warning. When no state row exists yet, it inserts one. A state write that changes
no row fails the tick: a copy rolls back and the last set stays. The tick runs on the shared `NpgsqlDataSource`, and no path holds two connections at once. It sends nothing
outward. One worker instance is the supported setup.

## The worker: `event-calendar-import`

`api/workers/EventCalendarWorker.cs`: one read at start, then hourly (`api/domain/EventCalendarImport.cs`). It asks the
calendar's source (10 seconds, 1 MB, no redirect), checks the whole list (`api/domain/EventCalendarRules.cs`) and
replaces the one row of `content.event_calendar`. A failed read, a faulty list, or one with under half the events or
month starts of the last keeps the last list, writes the time and a fixed cause, and logs one warning. It sends nothing
outward and no member data. Tests call one tick with a stub handler (`db/tests/EventCalendarImportTests.cs`).

## Settings (as the code reads them)

| Setting | Read by | Meaning |
|---|---|---|
| `TSR_CONTENT_DIR` | the worker, each tick; `content-load` |  The content directory inside the container. Unset, empty or missing: every tick keeps the last set with cause `no content directory`. The compose files mount the files read-only at `/var/tsr/content`; the default test stack sets this to that path, the dev stack leaves it empty; production sets it to the copy in the image (`hosts/api/Dockerfile`: the three text folders, not `downloads/`) |
| `TSR_EVENT_CALENDAR_URL` | `event-calendar-import`, each tick | The calendar's source. Absent (dev and production): the public address in the code. Set to nothing (every test stack and `db/tests`): no call |
| `TSR_CONTENT_SRC` | `docker-compose.dev.yml` only, never the code | The host directory mounted at `/var/tsr/content`. Default `./db/synthetic/content`; a parity run names the website's own content files |
| `TSR_YOUTUBE_CHANNEL_ID` | `YouTubeFeed`, `LatestVideos` for the saved list, and `V1Videos` for `data.meta.channelId` | Absent (dev and production): the channel in the code, `YouTubeFeed.DefaultChannel`, a public id. Present: the channel named. Set to nothing (every test stack and the test host of `db/tests`): no outside call, no list saved or served from the database, an empty list |
| `TSR_YOUTUBE_FEED_URL` | `YouTubeFeed` | The feed's address; `http` or `https` only. Empty: YouTube's own. In no compose file |

None is required: the API starts without them.

## Where things are

| Need | File |
|---|---|
| What the Library reads do today (requirements, decisions) | `capabilities/library-reads.md` |
| What the event calendar does today, app screens included | `capabilities/event-calendar.md`; the rows: `content.event_calendar` |
| Who sees which video guide; how one is added | `capabilities/video-guides.md`; the list: `api/video-guides.json`; the rule: `api/domain/VideoGuides.cs` |
| Words to use (Article, Slug, Published, Category, Tag ...) | `spec/glossary.md` |
| The HTTP contract, field shapes and limits | `spec/api.yaml` |
| Behaviour over HTTP | `spec/tests/v1-*.hurl` (test stack; `tools/contract-website.sh test`), `list-published-articles.hurl`, `holy-quran.hurl`, `calendar.hurl`, `video-guides.hurl` (`tools/contract-edge.sh`) |
| Module: registration, routes, workers, dependencies | `api/ContentModule.cs` |
| One Library slice end to end | `api/features/v1-articles/V1Articles.cs` (the others: `v1-article`, `v1-categories`, `v1-category-articles`, `v1-tags`, `v1-publications`, `v1-videos`) |
| The `/api/v1/` answer shape, ETag, 304, number clamps | `shared/api/WebsiteV1.cs` (shared with search) |
| The query and paging behind the article lists (`v1-articles`, `v1-category-articles`) | `api/domain/PublishedArticleList.cs` |
| The fields of an article in a list | `api/domain/ArticleListItem.cs` |
| Reading the content files, their bounds and failures | `api/domain/ContentFiles.cs`, `FrontMatter.cs` |
| Markdown to safe HTML (CommonMark with footnotes, pipe tables and bare web addresses as links, LIB-D18), reading time | `api/domain/ArticleHtml.cs` |
| One refresh, the half rule, the hash (the reads and the copy run on the shared `NpgsqlDataSource`, `shared/api`) | `api/domain/ContentRefresh.cs` |
| The two answers written from a value (surahs, the stub list), by a source-generated JSON context | `api/domain/ContentJson.cs` (`ContentJson.Tests.cs` writes them with reflection off) |
| The feed reader, the 30 minute copy and the saved list | `api/domain/LatestVideos.cs` |
| Database-backed tests | `db/tests/V1*Tests.cs`, `ContentRefreshTests.cs`, `ContentFilesTests.cs`, `LatestVideosTests.cs`, `YouTubeFeedTests.cs`, `LibraryReadsSchemaTests.cs`, `EventCalendarImportTests.cs` |
| The published content of the repository (published only, LIB-D19; the publication PDFs in `content/downloads/`, LIB-D10, carried by the site image only, LIB-R36): where it comes from, the import, the guard (LIB-R37) | `/content/README.md` (at the repository root), `tools/content-import.sh`, `tools/prove-content-import.sh`, `api/tests/ContentGuard.cs` |
| The synthetic content files (12 published, 2 drafts) | `db/synthetic/content/` (its `README.md` maps files to cases) |
| The article list and article pages of the static site (read from the `/api/v1/` routes, in the present website's markup; the body's rules are `site/ArticleBody.cs`) | `site/` |
| The article list's filters on the static site (`?category=`, `?tag=`; each card's categories and tags, the panel's tree and counts and the heading data are built in `site/ArticleFilters.cs`; the script only compares and hides) | `site/ArticleFilters.cs`, `site/ArticleIndexPage.razor` |
| The article list's search on the static site (`/articles/?q=`: the box, the status lines, the result template and every sentence are written hidden by `site/ArticleIndexPage.razor` and `ArticleFilters.cs`; the script, `setUpArticleListSearch` in `hosts/site/wwwroot/site.js`, asks `/api/v1/search` in the browser, shows results as text, and on failure shows a sentence over the whole list; the box is a form to the list, so a search is a page load; tests `hosts/site/tests/SearchBoxTests.cs`, `hosts/site/tests/js/site.test.js`) | `site/ArticleIndexPage.razor` |
| The publications page of the static site (`/tsr-publications/`; the tabs, their order and the sort are `site/Publication.cs`, the script's part is in `hosts/site/wwwroot/site.js`) | `site/PublicationsPage.razor` |
| The home page of the static site (`/`: the five newest articles, the category cards, the six videos; the rules are `site/Home.cs`, the cards are `ArticleFilters.Cards`, the card toggle is in `hosts/site/wwwroot/site.js`) | `site/HomePage.razor` |
| The Lectures page of the static site (`/lectures/`, browse and a language filter, and a search box that asks `/api/v1/lectures/search` in the browser; the browse list is read from `content/lectures/lectures.ndjson` at build time, not from the API; the file is the full one with phone numbers masked, the page reads eight keys: `capabilities/lectures.md`) | `site/Lectures.cs`, `site/LecturesPage.razor` |
| The fixed pages of the static site (`/<slug>/` for each `content/pages/*.md` but the publications page; read from `content/pages/` at build time, not from the API; the front matter, the text clean-up and the classes are `site/PageFiles.cs`, the markup `site/FixedPage.razor`; the build copies the files beside the program as `content-pages/`) | `site/PageFiles.cs` |
| The Self-reflection pages of the static site (`/self-reflection/en`, `/ur`, `/gu` and the entry; the words are `site/self-reflection.json`, the rules of what is written are `site/SelfReflection.cs`; scoring and storage are pure functions in `hosts/site/wwwroot/self-reflection.js`) | `site/SelfReflectionPage.razor` |
| Failure and pool tests of the reads and the copy (Docker) | `db/tests/ContentFailureTests.cs`, `ContentPoolTests.cs` (every route and the copy on a pool of one connection) |
| Tables | schema `content` in `api/ContentContext.cs` (used by the migrate job only), migrations in `api/Migrations/`, the three row types the copy stores (article, category, publication) in `api/ContentRows.cs`. The tables: `published_articles`, `categories`, `publications`, `refresh_state` (the Library copy); `articles` (the stub); `holy_quran`; `event_calendar` (one row); `latest_videos` (one row) |

Slugs, categories and tags of the Library copy are case-sensitive `text`, the written exception to "every text column
is citext" (`db/tests/SchemaGuardTests.cs`).

## Checks

```
tools/test-stack.sh up                             # the default test stack runs content-refresh over db/synthetic/content
tools/contract-website.sh test                     # waits for 12 published articles, then runs spec/tests/v1-*.hurl
TSR_STACK=n TSR_LANE_WORKERS=content-refresh tools/test-stack.sh up && TSR_STACK=n tools/contract-website.sh test   # on a lane
dotnet test db/tests                               # the refresh, the reader, the routes in process, the fake feed (Docker)
dotnet test domains/content/api/tests               # the guard over the root content/ folder (no Docker)
tools/prove-content-import.sh                      # the import script, on invented sources
```

Parity with today's website (by hand; the website runs locally, a lane is loaded with its content files; steps and the
last result in `docs/specs/website-port/parity-results.md`):

```
TSR_STACK=n TSR_CONTENT_SRC=<the website's content directory> TSR_LANE_WORKERS=content-refresh tools/test-stack.sh up
dotnet run tools/website-parity.cs -- <website base URL> http://localhost:810n            # tools/website-parity.cases
dotnet run tools/website-parity.cs -- <website base URL> http://localhost:810n --sweep    # every published article
```

A difference not listed in `tools/website-parity.allow` fails the run. A case may state its two expected statuses (`| expect 404 200`); the draft case runs only with `TSR_PARITY_DRAFT_SLUG` set (a draft's slug is never written in this repository). `contract-website.sh` has no `parity` side.

## Events

None yet.

## Placeholders

None left (`api/Planned.cs` is gone). The two recitation leaderboard routes the catalog first listed here are built in `classes`: they read class attendance (`domains/classes/CLAUDE.md`).

## Published views (rule 2; migration `PublishedViews`, read-only to the API role)

| View | Columns | Known readers |
|---|---|---|
| `v_quran` | id, surah, arabic, verses | classes (conduction) |
| `v_published_articles` | slug, title, excerpt, body_markdown, published_at, published_date_text, modified_date_text, author, language, reading_minutes, legacy_id, categories, tags (no HTML body); migration `PublishedArticlesView` | search (the article feed and the database fallback of article search) |

`GET /holy-quran` reads `content.holy_quran` itself (this domain's table: the 114 surahs and verse counts); classes' conduction screens read the same rows through `v_quran`.
