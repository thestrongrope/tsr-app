# Deployment

The production stack is `docker-compose.yml` at the repo root. The deployment tool (Dokploy) builds the images from the repository
and runs the file. It holds no secret and publishes no port; `hosts/api/tests/ProductionStackTests.cs` fails when that stops being true.

## Services

| Service | What it is | Runs |
|---|---|---|
| `db` | PostgreSQL 18; data in the volume `db-data` | always |
| `db-role` | creates the API's limited role `tsr_app` and sets its password | once per start |
| `migrate` | the API's JIT build (`hosts/api/Dockerfile` target `migrate`; Entity Framework cannot be native) with `--migrate`: applies the migrations not applied yet | once per start |
| `content-load` | the native API image with `--load-content`: copies the published content baked into the image (`/var/tsr/content`) into the database, then stops; exit 1 when it could not (the last set is kept) | once per start, after `migrate`; retried up to five times |
| `api` | the API, the native image (`hosts/api/Dockerfile` target `native`: one binary on a chiseled base: no .NET runtime, no shell and no package manager, so `docker exec ... sh` does not work; it opens one database connection before it listens); port 8080 | always |
| `workers` | the native API image with `--workers`: runs the workers named in `TSR_WORKERS` | always |
| `gotenberg` | PDF rendering for report downloads | always |
| `elasticsearch` | the search index; data in the volume `es-data` | always |
| `embeddings` | the embedding service of lecture search (`hosts/embeddings`, model `BAAI/bge-small-en-v1.5`, in the image, so it starts offline): reached by `api` and `workers` only, no port; memory limit 1 GB, about 260 MB at rest. Down: lecture search answers from keywords only | always |
| `notifier` | the WhatsApp gateway (`hosts/notifier`: Node and Baileys): holds the linked WhatsApp session and sends one message; no database, no port, no authentication of its own, so only `api` and `workers` reach it (`TSR_NOTIFIER_URL`, fixed at `http://notifier:3000`). Session files are in the volume `notifier-auth`. Down: the link routes answer 502 and no message is sent | always |
| `site-build` | the static site generator (`hosts/site`): reads the API, writes the pages into the volume `site-data` with the publication files (`content/downloads/`, about 187 MB, copied into the site-build image and from it into the volume at `/site/downloads/`) | once per start, after `content-load` has succeeded and `api` has started; retried up to five times |
| `site` | nginx serving `site-data`, read-only; port 80. It forwards one path, `/api/v1/`, to `api` (port 8080) and nothing else. Its image is the stock one with our configuration file baked in (`hosts/site/nginx.conf`, see "The site server and the old addresses"): an address the site does not publish answers 404 with the site's own `404.html` | always |
| `app` | the web copy of the member app (`hosts/app/Dockerfile`): Flutter Web as a release build served by nginx, port 80. It forwards nothing; the browser calls the API at the address compiled in (`TSR_APP_API_BASE_URL`). The image takes minutes to build | always |

Three services are reached from outside. Attach the API's host name to `api`, port 8080, the site's host name to `site`, port 80, and the app's host name to `app`, port 80. No path rule is needed on the proxy (8 Dec 2026): released app builds read the Library at `https://thestrongrope.com/api/v1/...`, and the site's own server hands that path to `api` inside the stack (`hosts/site/nginx.conf`), so attaching a host name to `site` is all a deployment does (the same for `www.`). While `api` is away that path answers 502. After the switch, `https://thestrongrope.com/api/v1/taxonomies/categories` must answer JSON, not the site's 404 page. The server's proxy (Traefik) is the
only proxy: the nginx gateway in `hosts/gateway/` belongs to the dev and test stacks.

## Settings

Set these in the deployment tool. A missing required setting stops the start and names itself.

| Name | Required | Notes |
|---|---|---|
| `TSR_DB_OWNER_PASSWORD` | yes | the owner role: migrations only. Fixed once the database volume exists |
| `TSR_APP_DB_PASSWORD` | yes | the API's role. Letters and digits only (it sits inside a connection string). Changing it takes effect at the next start |
| `TSR_ELASTICSEARCH_PASSWORD` | yes | fixed once the index volume exists |
| `TSR_FIREBASE_PROJECT_ID` | yes | the Firebase project whose sign-ins the API accepts |
| `TSR_APP_API_BASE_URL` | no | the API's public address as a browser reaches it, compiled into the web app at build time (no trailing slash; changing it needs a rebuild). Empty: `https://api.thestrongrope.com`. For the web app to work, also name the app's origin in `TSR_CORS_ORIGINS` and add the app's host name to the Firebase project's authorized domains |
| `TSR_WORKERS` | no | comma-separated worker names. Empty runs none: a deploy alone sends nothing. `push-drain` and `class-schedules` send to members' phones, `whatsapp-reminders` sends WhatsApp messages to teachers. `library-search-feed` fills both Library search indexes (articles and lectures) and sends nothing outward |
| `TSR_GOOGLE_SERVICE_ACCOUNT_B64` | no | a service account key in base64: push, Firebase account deletion, sheet reads |
| `TSR_PUBLIC_WEB_BASE` | no | the base of share links when `TSR_APP_WEB_BASE` is empty (PHP built its links on the account host), and always the base of the link in a quiz publish's push. With neither setting a class has no join link, a guide no share link, and a claim share is 500 |
| `TSR_APP_WEB_BASE` | no | the web app's public address, no path: the base of every link handed out to share (`shared/api/ShareLinks.cs`). A class join link is this plus `/join/<link>`, a quiz link `/mcq/<code>`, a parent invite `/link/<code>`, a claim link `/claim/<code>`, a guide link `/guide.php?guide=<slug>`. The web app's server sends a browser on to the page (`hosts/app/nginx.conf`), and the phone apps claim those paths on that host (a store build from 11 Dec 2026 on; the host serves the two app-link files from `hosts/app/well-known`). Unset: `https://app.thestrongrope.com` (`docker-compose.yml`). Set it empty for links on `TSR_PUBLIC_WEB_BASE` |
| `TSR_CORS_ORIGINS` | no | the browser origins that may call the API, comma-separated (for a web build of the app, e.g. `https://app.thestrongrope.com`). Empty allows none. An entry with a path, a trailing slash or a wildcard stops the start |
| `TSR_QUIZ_SETTINGS_SHEET_ID` | no | empty switches its feature off |
| `TSR_NOTIFIER_URL` | fixed | `http://notifier:3000` in `docker-compose.yml`: the WhatsApp gateway |
| `TSR_REPORT_API_KEY` | no | the key the WhatsApp notifier sends as the `X-API-Key` header to read `GET /reports/missing-conduction` (`domains/classes/capabilities/missing-conduction-reminder.md`). At least 32 characters, or the API does not start; empty, the route answers 500. The notifier's `REPORT_API_KEY` must hold the same value. Set it in Dokploy, never in git |
| `TSR_YOUTUBE_CHANNEL_ID` | no | not in the stack: the API reads the channel in the code. Do not set it empty, that switches the Home videos off |
| `TSR_EMBEDDINGS_URL` | fixed | `http://embeddings:8000` in `docker-compose.yml`: the embedding service. Empty or unreachable: the meaning layer of lecture search is off |
| `TSR_LECTURES_SEMANTIC_WEIGHT` | fixed | `0.25` in `docker-compose.yml`: above 0 switches the meaning layer on; 0 switches it off |
| `TSR_LECTURES_FILE` | fixed | `/var/tsr/lectures/lectures.ndjson`, set on `workers` only: the full lecture file copied into the image from `content/lectures/`; the feed `library-search-feed` (name it in `TSR_WORKERS`) indexes it. A change of the file reaches production by a deploy |
| `TSR_CONTENT_DIR` | fixed | `/var/tsr/content` in `docker-compose.yml`: the published text content (`articles/`, `categories/`, `pages/`) copied into the image from `content/`; the publication files are not in the API image. Not a setting to change |
| `TSR_APP_VERSIONS_FILE` | fixed | `/etc/tsr/app_versions.json` in `docker-compose.yml`: the app-version catalog copied into the API image from `domains/platform/app_versions.json` (minimum and recommended builds, release notes). To force an upgrade, raise `minimumBuild` there after the build is live in its store, then deploy. Not a setting to change |


## The WhatsApp device

The gateway has no authentication of its own. It is on its own network (`notifier-net`), which only `api` and `workers` share, and it has no published port: no other service of the stack and nothing outside can ask it to send. Never attach a host name to it. The gateway starts without a linked device. Link it by scanning the QR from the app's WhatsApp link screen (the admin link routes read it from the gateway), or by copying the session files of an existing link into the volume `notifier-auth` (mounted at `/app/whatsapp-auth`) while the gateway is stopped. Removing that volume unlinks the device. Never publish the gateway's port: anyone who can reach it can send as the linked number. `NOTIFIER_DISABLE_WHATSAPP=1` starts it with no session (the dev and test stacks set it; production must not).

## First start and later starts

A first start on an empty host creates the database, the limited role and every schema, then starts the API. The database is empty:
no member exists. Real data arrives by a separate load (`docs/specs/repo-structure.md` section 3.3).

A later start keeps both volumes and applies only new migrations. **Removing the volume `db-data` removes every member's data.**

## The static site

The site is rebuilt at every start of the stack, from what the API answers at that moment. A build that fails keeps the pages built
before. It writes a `robots.txt` that keeps crawlers out unless the deployment sets `TSR_SITE_NO_CRAWL=false` (unset is `true`; set it to `false` at the website switch, and the next build removes the file). It writes each page's canonical address (`<link rel="canonical">`) from `TSR_SITE_CANONICAL_BASE` (`https://thestrongrope.com` in `docker-compose.yml`), because the site answers with and without `www`; the not-found page and a page that only forwards name none, and a build without the setting writes none. It writes the Google Analytics tag into every page, with the measurement ID of the present website (`TSR_SITE_GA_ID` in `docker-compose.yml`, not a secret); a build without that setting, such as a test stack's or a local one, writes no tag and reports no visit. It starts only after `content-load` has succeeded, so it is built from the content of the deployed version; when the load fails the pages built before stay.
The content is part of the API image: a change of content reaches production only by a deploy. Until the first build has finished, `site` answers 403 and is reported unhealthy. A load that fails also makes the deploy command report a failure; `api`, `workers` and `site` still start on the new version and serve the content and pages they had.

### The site server and the old addresses

The server's configuration is the file `hosts/site/nginx.conf`, copied into the image by `hosts/site/Dockerfile.server`. It serves the pages, answers an unknown address with `404.html`, and forwards one path, `/api/v1/`, to the service `api` on port 8080 (looked up when a request comes, so the server starts without the API; 5 s to connect, 30 s to read; the caller's address is added to `X-Forwarded-For`, which the API reads behind a trusted proxy). Every redirect is relative (`absolute_redirect off`) but the two share-link redirects below, and the account host in those two is the only host name written in the file. The link file `/.well-known/apple-app-site-association` is served as `application/json`. The files of the old website that the new site still serves (the app link files, `duas/`, `uploads/`, the dark icons) are in `hosts/site/wwwroot/`.

| Old address | Answer |
|---|---|
| `/tag/<slug>` | 301 to `/articles/?tag=<slug>` |
| `/category/<slug>` | 301 to `/articles/?category=<slug>` |
| `/YYYY/MM/DD/<slug>`, `/YYYY/MM/<slug>` | 301 to `/articles/<slug>/` |
| `/feed`, `/feed/...` | 302 to `/articles/` |
| `/author/...`, `/page/<n>` | 301 to `/articles/` |
| `/home` | 301 to `/` |
| `/articles/importance-reality-awaiting-intezaar-imam-mahdi` | 301 to `/articles/importance-virtue-awaiting-intezaar-imam-mahdi/` |
| `/<slug>` that is no file or folder of the site, when `/articles/<slug>/` exists | 301 to `/articles/<slug>/` |
| `/account`, `/my-account`, `/register`, `/registration` (the old website's account pages) | 301 to `/` |
| An address with a comma, also written `%2C` (a bad index entry of the old website, `/articles/<slug>, /articles/<slug>`) | 301 to the part before the comma |

A shared join or quiz link on the website, `/join/<code>` or `/mcq/<code>`, answers 307 to the same path on `https://app.thestrongrope.com`, with its query string; the web app's server sends it on to the page.

**The account host (cut-over decision 7, `docs/specs/cutover/plan.md`).** The web app's server also answers for `account.thestrongrope.com` (`hosts/app/nginx.conf`, the second server): `/join/<code>`, `/mcq/<code>`, `/link/<code>`, `/claim/<code>` and `/guide.php?guide=<slug>` answer 302 to the same page of the web app on `https://app.thestrongrope.com`, any other address to its first page, and `/.well-known/assetlinks.json` and `/.well-known/apple-app-site-association` are served as files (`hosts/app/well-known-account`), because the phone apps open those links themselves. Nothing changes until the host name is attached to `app`, port 80, and its DNS leaves PHP: that is the switch, and it ends PHP's web pages. Not built: an answer for the files released app builds call on that host.

## Images built on GitHub

`.github/workflows/images.yml` builds the seven images the stack builds (api, migrate, site-build, site, app, notifier, embeddings) on GitHub's runners. A push to `main` publishes each to `ghcr.io/thestrongrope/tsr-app/<image>`, tagged `latest` and `sha-<commit>`; a pull request that changes a Dockerfile, the stack or the workflow builds them and publishes nothing. `hosts/api/tests/ImageWorkflowTests.cs` fails when the workflow and `docker-compose.yml` build different things. It costs nothing while the repository and the images are public and the runners are the standard ones.

**Not yet used by the server:** the stack still has `build:` for each service, so a deploy compiles on the server as before. Switching the stack to pull the images is a second step and needs three things settled first: the server's processor type (the workflow builds for x86-64 only), how the deployment tool is told to deploy after the images are published and not at the push (today it deploys at the push, before any image exists), and which tag the stack names. The web app's image has production's API address compiled in (`https://api.thestrongrope.com`).

## Not covered here

Backups and restore, the host names and certificates, moving members' data, and proving the outside services with real calls.
Each is its own issue under the epic "The store apps run on the new API".
