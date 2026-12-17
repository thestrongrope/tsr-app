# The cut-over: plan and the checks before it (draft, 4 Dec 2026)

A draft for the owner to decide on. Nothing here is started. It is built from `docs/status.md` and
`docs/specs/capability-map/README.md`; the older plan in `docs/specs/repo-structure/migration-from-tsr-account.md`
predates the rebuild and is not followed here.

## What "the cut-over" is

Two switches, in this order (owner, 6 Dec 2026: "the easiest cutover should be thestrongrope.com"):

1. **The public website first**: `thestrongrope.com` is served by this repository's static site and API instead of
   tsr-web. No member data moves, nothing is written, and pointing the domain back undoes it. It also does the work of
   check 8, the canary: the production path, TLS and the proxy under real traffic. Its gaps: "The first switch" below.
2. **Members' data and the store apps**: the data moves from MariaDB to PostgreSQL, and the store apps call the API of
   this repository instead of the PHP API. The rest of this document, from "The dependency that shapes the plan", is
   about this switch.

The wide-screen web app is part of the second switch (decisions 6 and 7).

## The first switch: the public website

**Done on 8 Dec 2026** (release 0.13.1; `docs/status.md`, "The website switch"): both host names are served by this repository's site, and the smoke test passed. What follows is the record of how it was prepared.

Checked on 6 Dec 2026 by reading tsr-web (`feat/app-links-well-known`, `109927c`; its `origin/main` is 7 commits ahead and
was not read) against `hosts/site`, `content/` and `docker-compose.yml`. Nothing was run and production was not looked at.

**Already here:** every page of the present site (home, articles and their filters, the fixed pages with the privacy
policy, publications, lectures, about, donate, self-reflection), the old WordPress addresses (`hosts/site/nginx.conf`), the
two app-link files, all images, the two dua pages and the publication files; the eight `/api/v1/` routes the app calls and the
search click route, with article and lecture search (answering on production since 29 Nov 2026, `docs/status.md`); the `site` and
`site-build` services of the production stack.

**Gaps, most serious first:**

| # | Gap | Why it matters | What closes it |
|---|---|---|---|
| 1 | **`thestrongrope.com/api/v1/*` must reach the API.** Released app builds read the Library there (`tsr_web_service.dart`: articles, categories, tags, search, lecture search, videos, publications), and the site's server forwarded nothing | Without it the app's Library, search and publications stop on the day the domain moves | **Written down, 6 Dec 2026** (`docs/deployment.md`): the site's host name is attached a second time, to `api`, with the path `/api/v1` and Strip Path off. No code is needed: on the synthetic stack the API answers those routes under the host name `thestrongrope.com`, and it reads the caller's address from the proxy's header as on its own host. **Changed, 8 Dec 2026 (owner: the deployment is the compose file and the images, with no extra proxy rule):** the site's server forwards `/api/v1/` to `api` itself (`hosts/site/nginx.conf`, checked by `hosts/site/selftest.sh` and `hosts/api/tests/ProductionStackTests.cs`; tried locally against a lane's API). Still to prove on production through the trial host |
| 2 | **`/join/{code}` and `/mcq/{code}`** answer 307 to the account host today; the new server has no such rule. Android claims both paths on this host, and the iOS link file lists `/mcq/*` | A shared join or MCQ link opened where the app is not installed ends on the 404 page | **Closed, 6 Dec 2026**: two 307 redirects in `hosts/site/nginx.conf`, checked by `hosts/site/selftest.sh`; after the second switch they point at the web app |
| 3 | **The iOS link file**: the copy here also lists `/join/*` and `/articles/*` | None: tsr-web's `main` (`0093ac3`) holds the same three paths; the difference was only on the local branch read on 6 Dec | **Closed, 7 Dec 2026**: nothing to change. **Then, 8 Dec 2026:** the file and the Android filters for `thestrongrope.com` and `www` gain exactly `/classes` (not `/classes/*`), the link of the weekly teacher reminder; the site answers 302 to `/` without the app |
| 4 | **Crawlers are kept out**: the build writes a `robots.txt` that refuses all (`TSR_SITE_NO_CRAWL: "true"` in `docker-compose.yml`) | Left on, the site drops out of search engines | Turned off at the switch by setting `TSR_SITE_NO_CRAWL=false` in the deployment tool (8 Dec 2026: the production stack reads the setting, unset keeps crawlers out). A sitemap exists on neither side |
| 5 | **Search boxes on the site** (closed, 8 Dec 2026): the article list and the Lectures page have a box that asks `/api/v1/search` and `/api/v1/lectures/search`, and the home page's `?q=` is read by both pages. The box, the status lines and the result templates are written hidden by the build; `hosts/site/wwwroot/site.js` does the rest. Files: `domains/content/site/ArticleIndexPage.razor`, `ArticleFilters.cs`, `LecturesPage.razor`, `Lectures.cs`, `hosts/site/wwwroot/site.js`, `site.css`; tests `hosts/site/tests/SearchBoxTests.cs`, `js/site.test.js`. Works only where the site's host forwards `/api/v1/*` to the API (gap 1); unproven on the real proxy, and not run against the synthetic stack (no stack was started). Differences from tsr-web: `domains/content/capabilities/lectures.md` section 9 | Readers keep article and lecture search on the website | Prove on the trial host name with gap 1 |
| 6 | **No analytics**: every page of the present site loads Google Analytics; `Layout.razor` loaded none | Visit figures stop at the switch | **Closed, 7 Dec 2026**: `Layout.razor` writes the tag on every page when the build is given `TSR_SITE_GA_ID`; the production stack names the ID of tsr-web's `main` (`hosts/site/tests/AnalyticsTests.cs`) |
| 7 | **The content is a copy**: 3 articles, 3 pages and the lecture file differ from the local tsr-web, and its `main` has moved | The new site would show older text | **Checked, 8 Dec 2026**: an import from tsr-web `main` (`0093ac3`, also the head on GitHub) changes nothing here; the generated site against the live site, 59 pages, and the Library routes against the live site, 67 cases: no difference that is not allowed. Still to do: a freeze of content edits in tsr-web. Was: a fresh `tools/content-import.sh` from tsr-web's `main` before the switch, then a freeze of content edits in tsr-web, or the edits made here from then on |
| 8 | **Videos are fixed at build time** on the home page; today they refresh hourly | A new video shows only after the next deploy | **Closed, 8 Dec 2026**: the cards stay as built; on load `site.js` asks `/api/v1/youtube?limit=6` once (`fetchJson`, 10 s limit) and replaces them when the answer is valid and differs; on any failure the build's cards stay and the console logs it. Text only, links and thumbnails from a checked 11-character id. Files: `hosts/site/wwwroot/site.js` (`videoViews`, `refreshVideos`, `setUpHomeVideos`), `domains/content/site/HomePage.razor` and `Home.cs` (`VideoKeys`, the `data-video-cards` grid and `template[data-video-card]`), tests `HomePageTests.cs` `TC_SITE_R70_01..03`, `site.test.js` `R70-01..05`. Not hourly server-side: it is as fresh as the API's 30-minute cache at each page load |
| 9 | **Left out**: the Decap editor (`/admin`, `/config.yml`, `/api/auth`, `/api/callback`), the API reference (`/docs`, `/api/swagger`), the two unversioned `/api/articles` routes, `/search-index.json` | No caller was found for any of them | Owner, 7 Dec 2026: editors are discontinued, changes go through GitHub, so the editor stays out; forwards are part of the website, and the two that were missing are built (`hosts/site/nginx.conf`, `selftest.sh`). **Read on 8 Dec 2026 in tsr-web `main` (`0093ac3`), and left out with a reason each:** `/api/articles` and `/api/articles/{slug}` are the editor's routes: they answer the whole article files, not the Library's shape, and are not limited to published articles; this repository copies published articles only (`content/README.md`), and the app reads `/api/v1/articles`. `/search-index.json` is read only by tsr-web's own article page, which the search box here replaces. `/docs` is a Swagger page over `/api/swagger` for developers; the reference here is `domains/content/spec/api.yaml` and `domains/search/spec/api.yaml`. Any of the three is built on the owner's word that someone uses it |
| 10 | **`/api/v1/taxonomies/categories/{slug}/articles` was not built here.** The app has a method for it and no caller was found (`docs/specs/website-port/operations.csv`) | An older released build that calls it would get 404 | **Closed, 8 Dec 2026**: built as the slice `domains/content/api/features/v1-category-articles/V1CategoryArticles.cs`, which shares the query and items of `v1-articles` through `domains/content/api/domain/PublishedArticleList.cs` (moved there from `V1Articles.cs`); requirements `LIB-R38` to `R42` in `domains/content/capabilities/library-reads.md`; tests `db/tests/V1CategoryArticlesTests.cs`, `domains/content/spec/tests/v1-category-articles.hurl`; the gateway block in `hosts/gateway/default.conf`, `RouteCatalog.NotInPhp`, the row of `website-port/operations.csv` now `built`. Differences from tsr-web: `library-reads.md` section 9 |
| 11 | **`www.thestrongrope.com`** | Android claims the app's links on it too | The same proxy rules for both host names |

**Checks before it:** the site's parity run again after the fresh import (13 Nov 2026: 67 cases and 501 articles, none
failed); search parity is as of 29 Nov 2026; then, with the proxy rule on a trial host name, the app's Library screens
against that host, and the two app-link files fetched as a phone fetches them (JSON, no redirect).

**The day:** the domain's two host names are attached to the new stack; a smoke test of the home page, one article, one
old address, `/api/v1/articles` and both link files; tsr-web stays up, unattached, for a week as the way back.

## The dependency that shapes the plan

The data has one home at a time. Once it moves, everything that still reads MariaDB is out of date:

- **The PHP web app** (110 pages). Checked against tsr-account 1.8.0 on 4 Dec 2026, only four small things
  are web only (a fifth, the `summary-report:read` grant, is no gap: read again on 8 Dec 2026, PHP's grant opens the page but
  gives no data without `reports:read`): the cross-member parent-links list (the app manages links per child); the quiz participation statistics by city; two how-to
  video links; and the legacy "extra students" clean-up, which 2 of 386 classes on the dev copy still need and
  which can be run on the web before the cut-over. The subject summary is covered by the app's class summary
  (compared field by field). The dashboard is left out on purpose. Nothing past sign-in has been
  checked in a browser.
- **The WhatsApp notifier** (Node) and the cron jobs. Built here (issue 248): the reminder rules, the `whatsapp-reminders` worker (due check, window, once-a-day rule, runs) and the six admin routes on this side's tables; the Node service is reduced to a gateway (`hosts/notifier`). Proved only with a stub gateway. **Still to prove:** a real send through the gateway, and moving the live WhatsApp session (a decision on the day).
  The notifier's missing-conduction reminder fetched a PHP page (`api_conduction_report.php`) over HTTP. Its source now
  exists here: `GET /reports/missing-conduction` (`domains/classes/capabilities/missing-conduction-reminder.md`). When the
  the worker reads it in process through classes' `ConductionReportSupply`; the route and its key (`TSR_REPORT_API_KEY`) stay for any other reader.
- **Files on the account host that released app builds call**: `quiz_info`, the claim link's page and the app-link
  files.

**Decided (owner, 4 Dec 2026): both PHP front ends are frozen at the cut-over**, the mobile API and the web app,
because the database itself changes. From that moment admins work in the app. The four differences above are
built here before the cut-over (decision 1 below).

## Checks before the cut-over, cheapest first

| # | Check | What it proves | State on 4 Dec 2026 |
|---|---|---|---|
| 1 | Close the known gaps: issue 180, the rest of tsr-account's 1.7 and 1.8 migrations, the export parity rerun, a diff of PHP's router for new routes | Parity on synthetic data is complete | Done on 4 Dec 2026 against tsr-account 1.8.0 (`fb99a56e`): issue 180 fixed (PR 186); PHP's router and the route catalog hold the same 230 routes; all seven migrations since the ported reference are here; export parity 41 of 41 the same |
| 2 | Data-load rehearsal on the real data, on the dev stack: every table, counts and checksums per table, timed, rerunnable | The move works, and how long it takes | The tables pass (5 Dec 2026): 64 targets with the place names, 0 rows rejected, 0 value differences over 637 columns, 36 seconds. The quiz competition's state imports too (6 documents), and the dev stack's database was reloaded from the same source. Open: whether to repeat it on a fresh production restore. Detail: `check-2-data-load.md` |
| 3 | Read parity on real data: every GET replayed for a sample of members against PHP and against this API, the JSON compared, only counts of differences reported | This API gives PHP's answers on real, irregular data | GET routes done with their query parameters (5 Dec 2026): 132 routes, 690 paths, 13 members: no status code differs and every route is equal, under rules the report lists (ties PHP leaves open, files, one permission added here). The three POST routes that only read are equal too (43 requests). Six real gaps were found and fixed (a surah's name key, a spaces-only topic, a score's rounding, a topic's trailing space, a number as text, a class's country with a trailing space in the access rules). Found on the way: PHP's own PDF maker fails on the large reports. 6 Dec 2026: the same for 44 members, 19 of them chosen for irregular data (no class, many classes, a child, a grant, asked for deletion and others): no status code differs and no gap was found. The same day, each route with a path parameter was also asked with the caller's own classes, quizzes and children: two more real gaps, both on a class's standard MCQ list (a question's code with trailing spaces, the order of codes with a hyphen), fixed in the data load and the slice. With both fixes on the dev stack the whole replay ran again: that list is equal for every member, and the five differences left are the clock, two database read timeouts and two slow answers of the sign-in emulator while the machine was busy (equal when run again alone). Open: search with a query. Detail: `check-3-read-parity.md` |
| 4 | Patrol on iOS, and every journey against the loaded copy | The write paths and the real app on both platforms | Android on synthetic data: reviewer 20 of 20, personas 39 of 39 (3 Dec 2026). iOS 27.2 simulator on synthetic data (6 Dec 2026, with the UIScene change of PR 215, without which the app does not launch): reviewer 15 of 20, personas 31 of 39; the 13 failures are journey and simulator limits or not traced yet, none shown to be the API. The loaded copy: not started, it needs the owner's decision. Detail: `check-4-patrol-ios.md` |
| 5 | Each outside service once for real: FCM to a test phone, Firebase account deletion on a test account, Google Sheets, a WhatsApp send | The fakes behave like the real services | None proven |
| 6 | Load test at the real data size | No slow query appears at real volumes | Run on 12 Dec 2026 on a copy of the real data in a throwaway lane (`develop` at `1d19092`, the API at 2 CPUs and 512 MB), read routes only, one repetition: no request failed; the one statement that is slow under load is the registrations report's unpaged list (p95 25 ms alone, 100 ms at 10 users, 526 ms at 50). Detail: `docs/specs/load-test/results.md`, the last section |
| 7 | Operations: a PostgreSQL backup and one restore drill, telemetry and alerts (issue 138), the production migrate step | A failure is seen and can be recovered from | The restore method is proved locally (9 Dec 2026): a `pg_dump` of the dev stack's database (the real data as loaded on 5 Dec) restored into a throwaway PostgreSQL 18 equals the source in schema, all 80 tables row for row, sequences and roles; dump 4 seconds, restore 6 seconds for 252 MB. The script and its report are kept with the private data run, not here. **Built 12 Dec 2026** (owner's choices: backups on the server only for now; before the cut-over only an outside check): the stack's service `db-backup` dumps the database after `migrate` at each start and daily, keeps a dump only after it restored into a scratch database, 14 days, in a volume on the same server; `.github/workflows/outside-check.yml` asks the API, the site and the web app every 15 minutes and a failed run mails the owner (`docs/deployment.md`, "Backups" and "The outside check"). Proved locally on the stack file with made-up settings: 80 tables dumped, restored and compared. The production migrate step is the stack's `migrate` service, run at every deploy; the last release with a new migration was 0.14.0 and the API has answered on production since (the server's own log was not read). **On production since 0.15.11 (12 Dec 2026)**: the first dump (21 MB) was kept after it restored and compared, read from the service's log, and the outside check passed once by hand. Not done: a copy of the backups off the server, a notice when a backup fails, and the rest of telemetry (issue 138, after the cut-over) |
| 8 | A canary with no member data: only the Library and `quiz/info` paths go to this API in production | The production path, TLS and the proxy work under real traffic | Done by the first switch (the website), which sends the Library paths here; `quiz/info` is not part of it |
| 9 | Dress rehearsal: the whole cut-over on a copy, timed, with the rollback carried out | The day's script works from start to end | Run once locally on the real data (9 Dec 2026, this repository at `1fbefa6`), and it ran to the end. The steps: a snapshot of the PHP database restored into a scratch MariaDB (75 tables, every checksum equal), an empty PostgreSQL migrated, the load (every row, 0 value differences) and the quiz state, a backup, the API and the `search-feed` worker started on it, and a smoke test (66 GET routes as five members, one of each role, and with no sign-in: no unexpected failure). **The window, snapshot to smoke test: 112 seconds** of the agreed hour. Rollback before the first write: this side is stopped and PHP was never changed. Rollback after it: a table was emptied on purpose, the backup restored and served again in 17 seconds, equal to the backup table for table. **Found:** a restored or freshly loaded database has no planner statistics, and a list route (`/admin/teachers`) ran into the read timeout (500) until the database was analysed; an `ANALYZE` after the load and after any restore belongs in the day's script (the load tool has done it itself since PR 254). Not rehearsed, because it cannot be done locally: the freeze of PHP on the production server (to be done by stopping its API and web containers), DNS, TLS and the `mobile-api` host, real Firebase sign-in (the emulator was used), the WhatsApp gateway, the store builds, and raising the minimum build in the real version catalog. The source was the local PHP copy as it stood, not a fresh production backup. The script and its report are kept with the private data run |
| 10 | A reviewer data set on production's API before the builds are submitted: the reviewer's member and what the review journey touches (a class, a quiz, Library content) | A store reviewer can sign in and walk the app while production holds no members' data | On production since 10 Dec 2026, by another route than planned: the owner chose a full load of the members' data (from the local copy of the PHP database, one day old), and the reviewer cohort came with it (11 users on `@demo.invalid`, AYD1 and AYD2, the reviewer's row with a Firebase uid, 17 enrolments; 0 rejected rows, 0 value differences; `docs/status.md`). So production holds members' data before the day, and `tools/reviewer-load.sh` must NOT be run there now: it empties the members. Still open: a sign-in as the reviewer on production, which proves the uid is the live Firebase account's. The script, for a production with no members: `tools/reviewer-load.sh` loads tsr-account's reviewer cohort (one teacher, ten students, classes AYD1 and AYD2, all `@demo.invalid`) into a migrated PostgreSQL, refuses a target holding any other member, and puts the real Firebase account's uid on the reviewer's row (`tools/data-load/README.md`). Proof: `tools/data-load/test/prove-reviewer-load.sh`. The day's load replaces the rows (`--truncate`), so anything written during review is discarded. The quiz state is loaded only on the day |
| 11 | The store build pipeline of this repository: Android and iOS builds with `TSR_API_BASE_URL=https://api.thestrongrope.com`, each approved and held for a manual release (App Store Connect: "Manually release this version"; Play Console: managed publishing) | The builds members get on the day call this API, and nothing is published before the data has moved | Codemagic builds this repository since 10 Dec 2026; the release workflows are not yet run: `codemagic.yaml` builds both apps from `main` with the base address, and fails a build whose compiled app lacks it or still names `mobile-api` (`tools/store-build-host-check.sh`). Proved locally: an APK, an AAB and an unsigned iOS archive built with the setting pass the check; the check refuses a wrong address, the old host and a missing file. Done 10 Dec 2026: the one Codemagic app was switched from tsr-account to this repository (its variable groups kept), and the PR check ran on `develop` and passed (build 15: packages at the workspace root, analyze, tests). tsr-account has no Codemagic builds now; the same setting switches it back. Since 11 Dec 2026 one tag starts both release workflows: `git tag -a app-v<version> <commit on main>` with the version line of `hosts/app/pubspec.yaml` (for example `app-v2.0.0+27`), then `git push origin app-v<version>`; `tools/store-build-ref-check.sh` refuses a tag that names another version or a commit that is not on `main`, and a build started by hand on another branch (proved by `tools/prove-store-build-ref-check.sh`, seven cases on a throwaway repository). Not proved: that a pushed tag starts the builds (the first `app-v` tag shows whether Codemagic's webhook passes tag pushes). Open: the first run of each release workflow, which needs `main` and proves the keystore reference `tsr-app-android` and the App Store Connect integration (neither was looked at); whether a pull request into `main` starts the check by itself; a signed iOS build (the version is 2.0.0+27 since 9 Dec 2026, so 27 is the minimum build to raise on the day) |

Checks 2 and 3 run on the dev stack only, which may hold real data. No row, name or number from them goes into
this repository, a log or a report: only counts and table names.

## The day

**Done on 13 Dec 2026** (`docs/status.md`, "The cut-over"): all eight steps, 21 minutes without service; the minimum build went out with release 0.15.12. What follows is the plan as it stood that morning.

Agreed with the owner on 13 Dec 2026. Both store builds (2.0.0+27) are approved and held (owner, 13 Dec 2026; not looked
at in the consoles). Each step is done on the owner's word.

| # | Step | Time | Notes |
|---|---|---|---|
| 1 | Stop the PHP API and web app containers; keep a final MariaDB snapshot | 5 min | From here members have no service |
| 2 | The final load into production PostgreSQL with `--truncate`, then the quiz state | 2 to 5 min | It replaces the copy of 10 Dec. Counts and checksums must meet the rules the rehearsal set (112 seconds there) |
| 3 | Sign in once as a member on `api.thestrongrope.com` | 5 min | Up to here the way back is to start PHP again |
| 4 | Switch the domains in Dokploy: `mobile-api.thestrongrope.com` to the API, `account.thestrongrope.com` to the web app ("Step 4 in Dokploy" below) | 10 min | Before step 6: an old build learns it must upgrade only once `mobile-api` reaches this API. No DNS change and no certificate wait |
| 5 | Release both held builds by hand | 5 min | Play takes a few hours to reach phones, Apple up to a day |
| 6 | Raise the minimum build to 27: set the date in PR 317, merge it, then the release PR, the tag and the deploy | 15 min | Some hours after step 5, so a member told to upgrade finds the build in the store. `GET /app-version` then answers 27 for both platforms |
| 7 | Name the sending workers (`push-drain`, `class-schedules`, `whatsapp-reminders`) in production's `TSR_WORKERS` | 5 min | Without it no push notification or class reminder goes out |
| 8 | Link the WhatsApp gateway on production by QR scan | 5 min | The live session moves here |

If the load or its checks fail inside the window, PHP is started again and the day moves.

### Step 4 in Dokploy

Read on 13 Dec 2026 (the Domains tab of both stacks and the public DNS; nothing was changed). The PHP stack (`account`)
and this repository's stack (`app`) are in the same Dokploy project on the same server. All five host names resolve to
the same Cloudflare proxy addresses and every domain entry shows "Cert: none", so Cloudflare holds the certificates and
no DNS record changes.

| Host name | Today | After the switch |
|---|---|---|
| `mobile-api.thestrongrope.com` | stack `account`, service `mobileapi`, port 80 | stack `app`, service `api`, port 8080 |
| `account.thestrongrope.com` | stack `account`, service `webapp`, port 80 | stack `app`, service `app`, port 80 |

1. In the `account` stack's Domains tab, remove `mobile-api.thestrongrope.com` and `account.thestrongrope.com`.
2. In the `app` stack's Domains tab, add the two host names as in the table, path `/`, HTTPS on, no certificate, like
   the entries already there.
3. Redeploy the `app` stack: Dokploy applies a domain change only on a deploy. The API restarts for a minute or two,
   inside the window.
4. `https://mobile-api.thestrongrope.com/health` answers as `api.thestrongrope.com` does, and
   `https://account.thestrongrope.com/` shows the web app.

The account host then serves the web app under its own name; it does not redirect to `app.thestrongrope.com`. The way
back before the first write: the two entries are put back on the `account` stack and it is started again.

Rollback: before this API accepts its first write, switch back. After that, fix forward; PHP is not brought back
(decision 6).

Open, not built or checked:

- Whether an old build's requests reach this API unchanged through `mobile-api` (path prefix, certificate). If not, old
  builds get errors instead of the upgrade screen.
- Links already shared on the account host (`/join/<code>`, `/claim/<code>`, `/guide.php?guide=<slug>`) opening in the
  web app after step 4 (decision 7).

## Go or no-go

- Check 3 shows no unexplained difference.
- The rehearsal's load and its rollback both finished inside the agreed window.
- A restore from backup has been done once.
- Every outside service has one real success.
- Both store builds are approved and held (check 11).

## Decisions (owner, 5 Dec 2026)

1. **The five web-only differences are built here before the cut-over** (answer: "Yes"). Read as all five, of which four need building: the cross-member
   parent-links list, the `summary-report:read` grant, the quiz participation statistics by city, the two how-to video links
   and the legacy "extra students" clean-up. The `summary-report:read` grant was closed on 8 Dec 2026 with nothing built: on PHP it
   opens the page but every figure is limited by `reports:read`, which the app's route already asks for (`php-web.md`). The PHP web app is frozen at the cut-over, with the PHP API. The frozen web app is
   switched off (decision 6).
2. **A forced upgrade at the move, and no adapter.** A new app build calls this API, and every older build is made to
   upgrade (the minimum build in the version catalog). So released builds do not need to reach this API. What it needs: the
   new build live on both stores before the move, and the host old builds call still answering the version check, so that an old
   build learns it must upgrade (decision 7 says which host and what answers it).
   **The new build calls `api.thestrongrope.com`** (owner, 5 Dec 2026), a host of its own for this API, so the hosts old
   builds know are not reused for it.
3. **WhatsApp keeps Baileys**: the Node service stays, reduced to the session and sending one message (`hosts/notifier`, no database). The rules and tables are here: the worker `whatsapp-reminders` starts due reminders and reads the missing-conduction report in process (classes supplies it). Built and proved with a stub gateway; **still to prove:** a real send, and the move of the live session (hosting, volume, who scans).
4. **PHP is under a code freeze from the week of 7 Dec 2026**: only critical fixes. So tsr-account stops moving and parity is
   measured against a fixed target (1.8.0 plus the two class-code fixes merged on 5 Dec).
5. **The window on the day is about one hour** (owner, 5 Dec 2026: "a small downtime about 1hr while we switch databases").
   This is the "agreed window" of the go or no-go list: from the freeze of PHP's writes to the new API taking writes. If the
   load and its checks are not done inside it, PHP's writes are turned back on and the move is tried another day.
6. **PHP is not live after the switch** (owner, 5 Dec 2026: it points to the MariaDB database). So there is no read-only PHP
   period, and the frozen web app is switched off (this closes the open part of decision 1). The fallback is the final
   MariaDB snapshot and the stopped PHP stack; rollback is only possible before this API takes its first write (the day,
   step 4).
7. **`account.thestrongrope.com` is repointed to `app.thestrongrope.com`** (owner, 5 Dec 2026), the web build of the app.
   What follows, not yet built or checked:
   - Released mobile builds call `mobile-api.thestrongrope.com` (`hosts/app/lib/core/constants/app_constants.dart`), not the
     account host. **`mobile-api.thestrongrope.com` is switched to `api.thestrongrope.com`** (owner, 5 Dec 2026), so this
     API answers old builds and its `GET /app-version` tells them to upgrade (decision 2). Not checked: that an old build's
     requests reach this API's routes unchanged through that host (path prefix, certificate), and that the minimum build
     is raised in this API's version catalog at the move.
   - Links already shared on the account host must open in the web app: `/join/<code>`, the parent invite link, the claim
     link `/claim/<code>` and the guide link `/guide.php?guide=<slug>` (`TSR_PUBLIC_WEB_BASE`).
   - **Joining is finished in the app (8 Dec 2026):** the join screen calls `POST /classes/join` itself instead of handing over to the account host's page, so a join link no longer depends on the PHP page (`domains/classes/capabilities/class-join.md`).
   - The desktop app page `/desktop_app.php` (tsr-account 1199; public, linked only from the admin menu) has no page here.

## Not checked

- How released builds are configured to find the API, and what production's proxy can do. Decision 2 depends on both.
- The effort of each check. No estimate is made.
- "Purge expired deletion contact details" (capability map, Background work): whether it needs a job here.
