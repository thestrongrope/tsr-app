# Deployment

The production stack is `docker-compose.yml` at the repo root. The deployment tool (Dokploy) runs the file; it builds nothing: our
seven images are built on GitHub and pulled at each deploy ("Images built on GitHub" below). It holds no secret and publishes no port; `hosts/api/tests/ProductionStackTests.cs` fails when that stops being true.

## Services

| Service | What it is | Runs |
|---|---|---|
| `db` | PostgreSQL 18; data in the volume `db-data` | always |
| `db-role` | creates the API's limited role `tsr_app` and sets its password | once per start |
| `migrate` | the API's JIT build (`hosts/api/Dockerfile` target `migrate`; Entity Framework cannot be native) with `--migrate`: applies the migrations not applied yet | once per start |
| `db-backup` | PostgreSQL 18's own tools in a loop: a dump of the database at each start and once a day, kept only after it restored; 14 days in the volume `db-backups` ("Backups" below) | always |
| `db-backup-offsite` | rclone in a loop: every hour it copies the dumps, encrypted, to a private Cloudflare R2 bucket and compares them; it reads `db-backups` and nothing else. Without its settings it does nothing and says so in its log ("Backups" below) | always |
| `content-load` | the native API image with `--load-content`: copies the published content baked into the image (`/var/tsr/content`) into the database, then stops; exit 1 when it could not (the last set is kept) | once per start, after `migrate`; retried up to five times |
| `api` | the API, the native image (`hosts/api/Dockerfile` target `native`: one binary on a chiseled base: no .NET runtime, no shell and no package manager, so `docker exec ... sh` does not work; it opens one database connection before it listens); port 8080 | always |
| `workers` | the native API image with `--workers`: runs the workers named in `TSR_WORKERS` | always |
| `gotenberg` | PDF rendering for report downloads | always |
| `elasticsearch` | the search index; data in the volume `es-data`. A newer version changes that data and the older one then refuses to start on it: to go back, remove the volume too; the workers fill the indexes again, but the record of what was searched (`tsr-analytics`, the search report) lives only there and is lost | always |
| `embeddings` | the embedding service of lecture search (`hosts/embeddings`, model `BAAI/bge-small-en-v1.5`, in the image, so it starts offline): reached by `api` and `workers` only, no port; memory limit 1 GB, about 260 MB at rest. Down: lecture search answers from keywords only | always |
| `notifier` | the WhatsApp gateway (`hosts/notifier`: Node and Baileys): holds the linked WhatsApp session and sends one message; no database, no port, no authentication of its own, so only `api` and `workers` reach it (`TSR_NOTIFIER_URL`, fixed at `http://notifier:3000`). Session files are in the volume `notifier-auth`. Down: the link routes answer 502 and no message is sent | always |
| `site-build` | the static site generator (`hosts/site`): reads the API, writes the pages into the volume `site-data` with the publication files (`content/downloads/`, about 187 MB, copied into the site-build image and from it into the volume at `/site/downloads/`) | once per start, after `content-load` has succeeded and `api` has started; retried up to five times |
| `site` | nginx serving `site-data`, read-only; port 80. It forwards one path, `/api/v1/`, to `api` (port 8080) and nothing else. Its image is the stock one with our configuration file baked in (`hosts/site/nginx.conf`, see "The site server and the old addresses"): an address the site does not publish answers 404 with the site's own `404.html` | always |
| `app` | the web copy of the member app (`hosts/app/Dockerfile`): Flutter Web as a release build served by nginx, port 80. It forwards nothing; the browser calls the API at the address compiled in (`https://api.thestrongrope.com`, set where the image is built). It tells browsers to keep to https for its address for 30 days after a visit (`Strict-Transport-Security`, `hosts/app/nginx.conf`), so the address must keep a valid certificate; to take that back, send `max-age=0` for 30 days | always |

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
| `TSR_BACKUP_R2_ENDPOINT`, `TSR_BACKUP_R2_BUCKET`, `TSR_BACKUP_R2_KEY_ID`, `TSR_BACKUP_R2_SECRET`, `TSR_BACKUP_PASSWORD`, `TSR_BACKUP_PING_URL` | no | the copy of the backups off the server: all six or none ("Backups" below). With one missing the copy is off; the start is not stopped |
| `TSR_IMAGE_TAG` | no | which published set of our seven images the stack runs. Unset: `latest`, the set of the last push to `main`. To pin or roll back, set `sha-<the full commit of main>` and deploy; remove it to follow `latest` again |
| `TSR_WORKERS` | no | comma-separated worker names. Empty runs none: a deploy alone sends nothing. `push-drain` and `class-schedules` send to members' phones, `whatsapp-reminders` sends WhatsApp messages to teachers. `library-search-feed` fills both Library search indexes (articles and lectures) and sends nothing outward. `event-calendar-import` reads the event calendar's source hourly and sends nothing outward. `quiz-reminders` queues a notification to the quiz admins' phones about an episode that has no questions the day before it starts; it runs only once the owner adds its name. **Add it only after the release that knows the name is deployed: an unknown name stops the whole `workers` container, push included.** Then check `GET /calendar` before the app build that shows the calendar goes out |
| `TSR_EVENT_CALENDAR_URL` | no | not in the stack: `docker-compose.yml` does not pass it, so production asks the address in the code (the calendar's source). Setting it in the deployment tool does nothing |
| `TSR_GOOGLE_SERVICE_ACCOUNT_B64` | no | a service account key in base64: push, Firebase account deletion, sheet reads |
| `TSR_PUBLIC_WEB_BASE` | no | the base of share links when `TSR_APP_WEB_BASE` is empty (PHP built its links on the account host), and always the base of the link in a quiz publish's push. With neither setting a class has no join link, a guide no share link, and a claim share is 500 |
| `TSR_APP_WEB_BASE` | no | the web app's public address, no path: the base of every link handed out to share (`shared/api/ShareLinks.cs`). A class join link is this plus `/join/<link>`, a quiz link `/mcq/<code>`, a parent invite `/link/<code>`, a claim link `/claim/<code>`, a guide link `/guide.php?guide=<slug>`. The web app's server sends a browser on to the page (`hosts/app/nginx.conf`), and the phone apps claim those paths on that host (a store build from 11 Dec 2026 on; the host serves the two app-link files from `hosts/app/well-known`). Unset: `https://app.thestrongrope.com` (`docker-compose.yml`). Set it empty for links on `TSR_PUBLIC_WEB_BASE` |
| `TSR_CORS_ORIGINS` | no | the browser origins that may call the API, comma-separated (for a web build of the app, e.g. `https://app.thestrongrope.com`). Empty allows none. An entry with a path, a trailing slash or a wildcard stops the start |
| `TSR_CONNECTOR_URL` | with people named | this API's public address (`https://...`, no trailing slash): the sign-in's issuer, and `/mcp` on it is the address a member gives the AI app. People named without it stop the start |
| `TSR_CONNECTOR_WEB_URL` | with people named | the web app's public address, the same form: the Allow page is on it |
| `TSR_CONNECTOR_USERS` | no | who may connect their AI app: user ids, comma-separated, during a pilot, or `all` for every member who may open reports. Empty, the default, switches the connector off: every route of it answers 404. Which apps may connect is in code (`domains/identity/api/domain/ConnectedApps.cs`) |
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

The server's configuration is the file `hosts/site/nginx.conf`, copied into the image by `hosts/site/Dockerfile.server`. It serves the pages, answers an unknown address with `404.html`, and forwards one path, `/api/v1/`, to the service `api` on port 8080 (looked up when a request comes, so the server starts without the API; 5 s to connect, 30 s to read; the caller's address is added to `X-Forwarded-For`, which the API reads behind a trusted proxy). Every redirect is relative (`absolute_redirect off`) but the two share-link redirects and the video redirect below; the web app's host and the content host in those are the only host names written in the file. The link file `/.well-known/apple-app-site-association` is served as `application/json`. The files of the old website that the new site still serves (the app link files, `duas/`, `uploads/`, the dark icons) are in `hosts/site/wwwroot/`.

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

### Media that is not in the repository (the content host)

Large files that are content, not source (today the video guides in `video-guides/`: `class-form-guide.mp4`, `mcq-conduction-guide.mp4`, `class-admin-tour.mp4` and `cc-admin-tour.mp4`), are not in this repository and not in the `app` stack. They are served by `https://content.thestrongrope.com`: a stack of its own in Dokploy (`tsr-content`, a stock nginx) that serves the volume `tsr-content-beiq7i_web` read-only. A deploy of the `app` stack does not touch it. Nothing fills the volume by itself: a file is put there by hand, and **it has no backup on the server**, so keep the original elsewhere.

To add a file, from a machine with ssh access to the server (`postgres:18` is only a helper image the server already has):

```
ssh <server> 'docker run --rm -i --network none -v tsr-content-beiq7i_web:/web postgres:18 \
  sh -c "mkdir -p /web/<folder> && cat > /web/<folder>/<name> && chmod 755 /web/<folder> && chmod 644 /web/<folder>/<name>"' < <local file>
```

Then open `https://content.thestrongrope.com/<folder>/<name>`. App builds up to 2.1.0 link to the first three addresses themselves, so never move or rename those files.

To add a video guide: put the file on the content host (above), then add one entry to `domains/content/api/video-guides.json` (title, one-line description, the https address, and the groups that see it: `members`, `teachers`, `class-admins`, `cc-admins`; super admins see all) and release the server. No app release is needed (`domains/content/capabilities/video-guides.md`).

App builds up to 2.0.0 open the video at `https://thestrongrope.com/video-guides/mcq-conduction-guide.mp4`; the site server answers that one address with 302 to the same path on the content host (`hosts/site/nginx.conf`, checked in `hosts/site/selftest.sh`). The file must be on the content host before a release with this redirect is deployed.

The book *Tahzeeb-ul-Islam*, which the level 4 guide links to by section, is the folder `syllabus/tehzeeb/` on the content host. The links use the account host's old address; the web app's server forwards `/syllabus/tehzeeb/` there (`hosts/app/nginx.conf`, checked in `hosts/app/selftest.sh`). The original files are in the archived PHP repository, `web/syllabus/tehzeeb/`.

**The account host (cut-over decision 7, `docs/specs/cutover/plan.md`).** The web app's server also answers for `account.thestrongrope.com` (`hosts/app/nginx.conf`, the second server): `/join/<code>`, `/mcq/<code>`, `/link/<code>`, `/claim/<code>` and `/guide.php?guide=<slug>` answer 302 to the same page of the web app on `https://app.thestrongrope.com`, the older links PHP's website shared (`/?c=<class>`, `/?sq=<mcq>`, `/?guide=<slug>`, `/?register=class` and their `.php` forms; checked by `hosts/app/selftest.sh`) to the page they meant, any other address to its first page, and `/.well-known/assetlinks.json` and `/.well-known/apple-app-site-association` are served as files (`hosts/app/well-known-account`), because the phone apps open those links themselves. Nothing changes until the host name is attached to `app`, port 80, and its DNS leaves PHP: that is the switch, and it ends PHP's web pages. Not built: an answer for the files released app builds call on that host.

## Images built on GitHub

`.github/workflows/images.yml` builds our seven images (api, migrate, site-build, site, app, notifier, embeddings) on GitHub's runners, for x86-64 only (the server's processor type). A push to `main` publishes each to `ghcr.io/thestrongrope/tsr-app/<image>`, tagged `latest` and `sha-<commit>`; a pull request into `develop` that changes a Dockerfile, the stack or the workflow builds them, scans them and publishes nothing. The packages are public, so the server pulls without signing in. It costs nothing while the repository and the images are public and the runners are the standard ones.

The stack builds nothing. Each of the nine services that run our images names `ghcr.io/thestrongrope/tsr-app/<image>:${TSR_IMAGE_TAG:-latest}` with `pull_policy: always`, so every deploy asks the registry again. `hosts/api/tests/ImageWorkflowTests.cs` fails when the stack and the workflow name different images, when a `build:` returns to the stack, or when an image's Dockerfile or target changes unnoticed.

**The order of a release** (the whole process, with its checks and tags: `docs/release.md`). A merge into `main` starts the workflow. When all seven images are published, its job `deploy` calls the deployment tool's deploy hook, and Dokploy pulls the new set and starts it. The job fails when the hook did not queue a deploy (it must answer 200). The web app's image has production's API address compiled in (`https://api.thestrongrope.com`); the setting `TSR_APP_API_BASE_URL` no longer exists.

**What is not closed:** a workflow on any branch of the repository can still be changed to publish an image as `latest` (the packages follow the repository's write access). The next release overwrites it before it deploys, but a deploy started by hand in between would run it. Pinning `TSR_IMAGE_TAG` to a sha closes it for as long as the pin stays.

**Roll back or pin:** set `TSR_IMAGE_TAG=sha-<commit>` in Dokploy and deploy. The stack file of the deployed branch is still the newest one, so this suits a fault in the code, not a release that changed the stack file itself. Before going back to an image that does not know `event-calendar-import`, remove that name from `TSR_WORKERS` (on the owner's word): an unknown name stops every worker, push included. A version from before `member_profiles.birth_year` (issue 410) does not clear it on account deletion: after rolling back to one, clear it for the accounts deleted meanwhile.

### The security check

`.github/workflows/security.yml` checks each release before its merge into `main` (`docs/release.md`, step 3) and, every Monday, every image production runs. The scripts are in `tools/security/` and run the same way on a Mac with Docker.

| Job | Looks at | Stops the release |
|---|---|---|
| secrets | the whole git history, with Gitleaks | on any finding that `.gitleaksignore` does not name |
| packages | the lock files, with Trivy; the .NET packages, with NuGet's own audit | on a high or critical fault that has a fix (NuGet's audit: any high or critical one) |
| images | our seven images, built from the release, with Trivy | on a high or critical fault that has a fix |
| code | the code with Semgrep, the workflows with zizmor | never: the findings go to the repository's Security tab |

When it fails: a secret is revoked first, then removed. A fault in an image or a package is fixed by the newer version; if it does not reach us or the fix must wait, add it to `.trivyignore` (an image of others: `tools/security/outside.trivyignore`) with the reason and an end date. A made-up test value goes in `.gitleaksignore` by its fingerprint.

The Monday run also scans the images of others that the stack runs (PostgreSQL, Elasticsearch, Gotenberg, rclone); they stop no release. Not covered: the server itself, and whether we follow a law or a standard. GitHub adds CodeQL, Dependabot alerts and secret scanning from the repository's settings.

**Set once in Dokploy and on GitHub (not done by the repository):**

1. Dokploy must not deploy at the push: no image exists yet at that moment, so it would start the previous set again. The hook, though, works only while the stack's Auto Deploy is on (it answers 400 otherwise). So give the stack the repository as a plain Git source (the public address, branch `main`), which has no push trigger of its own, and leave Auto Deploy on. With the GitHub source and Auto Deploy on, each release deploys twice: the old set at the push, the new set after the images.
2. Leave the stack's watch paths empty: the hook is sent no list of changed files, and with watch paths set it answers "Watch Paths Not Match" and deploys nothing.
3. Store the stack's webhook address (Dokploy, the stack's Deployments tab) as the secret `DOKPLOY_DEPLOY_HOOK` of the GitHub environment `production` (repository Settings, Environments), never as a repository secret. That environment allows the branch `main` only (set 11 Dec 2026), so a workflow on another branch cannot read the address and cannot start a deploy. Whoever has the address can start a deploy of `main` and nothing else.
4. Remove `TSR_APP_API_BASE_URL` from Dokploy's settings: nothing reads it.

Not checked against the server: the hook's behaviour above is read from Dokploy's source (its `canary` branch, 11 Dec 2026), not from the version installed.

## Backups

**What is taken.** The service `db-backup` dumps the whole database (`pg_dump`, custom format) when the stack starts, after `migrate`, and
then once a day. Before a dump is kept it is restored into a scratch database, `tsr_restore_check`, and the number of tables is compared
with the source; the scratch database is then dropped. So every dump in the volume has restored once. Dumps older than 14 days are removed.

**Where it is kept: the volume `db-backups`, on the same server** (the owner's choice, 12 Dec 2026, "for now"). It protects against a bad
release, a bad migration, a mistaken delete and a lost container. **It does not protect against a lost server or a lost disk**; the copy
below does, once it is switched on.

**The copy off the server.** Every hour the service `db-backup-offsite` encrypts the dumps, copies the new ones to a private Cloudflare R2
bucket and compares every copy with its dump. It never deletes or overwrites a copy: the bucket's own rules clean up. Until its six
settings are set its log says `db-backup-offsite: OFF`. To switch it on (the owner):

1. Cloudflare: enable R2, create a private bucket, add a bucket lock of 30 days (no copy can be deleted earlier, not even with the
   server's key) and a lifecycle rule that deletes after 90 days.
2. Create an R2 API token, "Object Read & Write", for this bucket only. It gives the key id, the secret and the endpoint
   (`https://<account id>.r2.cloudflarestorage.com`).
3. Create a check at healthchecks.io (period 1 hour, grace 2 hours) and see that its test notice arrives. Its address is
   `TSR_BACKUP_PING_URL`.
4. Choose a long password for `TSR_BACKUP_PASSWORD` and first save it in a password manager **outside this server**: without it no copy
   can ever be opened. Do not change it later: older copies stay encrypted with the old one and the comparison fails.
5. Set the six settings, deploy, and look for `db-backup-offsite: copied and compared` in the log and for the dump in the bucket.

**How a failure shows.** The service writes one line per run to its log: `db-backup: kept <file> (<bytes> bytes), restored and compared`,
or `db-backup: FAILED for <file>, nothing kept`. With the copy off the server switched on, the ping stops when no dump is younger than
26 hours, when a copy fails or differs, and when the server is gone; healthchecks.io then sends the notice. Without it nothing sends one:
read the log in Dokploy (the stack's Logs, service `db-backup`) after a release and from time to time.

**To restore** (on the server, in the stack's folder; the owner's decision, each time). List the dumps, restore the chosen one into a new
database, check it, and only then point the stack at it or copy from it:

```bash
docker compose exec db-backup sh -c 'ls -l /backups'
docker compose exec db-backup sh -c 'createdb -h db -U tsr tsr_restored && pg_restore --exit-on-error -h db -U tsr -d tsr_restored /backups/<file>'
```

**To restore when the server is gone** (any computer with Docker). Write a file `restore.env` with the values from the password manager:

```
RCLONE_CONFIG_R2_TYPE=s3
RCLONE_CONFIG_R2_PROVIDER=Cloudflare
RCLONE_CONFIG_R2_REGION=auto
RCLONE_CONFIG_R2_ENDPOINT=<TSR_BACKUP_R2_ENDPOINT>
RCLONE_CONFIG_R2_ACCESS_KEY_ID=<TSR_BACKUP_R2_KEY_ID>
RCLONE_CONFIG_R2_SECRET_ACCESS_KEY=<TSR_BACKUP_R2_SECRET>
RCLONE_CONFIG_OFFSITE_TYPE=crypt
RCLONE_CONFIG_OFFSITE_REMOTE=r2:<TSR_BACKUP_R2_BUCKET>
RCLONE_CONFIG_OFFSITE_FILENAME_ENCRYPTION=off
TSR_BACKUP_PASSWORD=<TSR_BACKUP_PASSWORD>
```

Then fetch and decrypt the copies into the folder `restored`, and use `pg_restore` as above on a PostgreSQL 18:

```bash
docker run --rm --env-file restore.env -v "$PWD/restored:/restored" --entrypoint sh rclone/rclone:1.76.1 -c 'RCLONE_CONFIG_OFFSITE_PASSWORD="$(printf %s "$TSR_BACKUP_PASSWORD" | rclone obscure -)" rclone copy offsite: /restored'
```

`restore.env` holds secrets and `restored` holds real member data: delete both when the restore is done.

A dump does not undo a migration by itself: restore the dump taken before that release (each deploy takes one after `migrate`, so the
last dump of the release before) and pin the images to that release (`TSR_IMAGE_TAG`, "Images built on GitHub").

**Proved** (12 Dec 2026, locally, the stack file's own `db`, `db-role`, `migrate` and `db-backup` with made-up settings and the published
`migrate` image): 80 tables dumped, restored and compared; the restore above gave 80 tables; a wrong password gave the `FAILED` line and
kept nothing. Not proved: a run on production, the daily repeat and the 14-day removal (each needs time to pass).

## The outside check

`.github/workflows/outside-check.yml` asks `https://api.thestrongrope.com/health`, the site's first page and the web app's first page
every 15 minutes from GitHub, three tries each. A failed run is the notice: GitHub mails it to whoever last changed the schedule (their
GitHub notification settings, "Actions": "Send notifications for failed workflows only"). It checks that the three answer, nothing more:
not a worker, not the database's backup, not a slow answer. GitHub may run a schedule late, and stops schedules in a repository with no
activity for 60 days. The rest of the telemetry is issue 138.

## Not covered here

The host names and certificates, moving members' data, and proving the outside services with real calls.
Each is its own issue under the epic "The store apps run on the new API".
