# Looking after production

For whoever is on duty. Written on 13 Dec 2026, the day of the cut-over (`docs/status.md`, "The cut-over"). It says where
things are, how to see that they work, what to do when something fails and what never to do. The services and settings
themselves are in `docs/deployment.md`; releasing is `docs/release.md`.

## What runs where

| Address | What answers |
|---|---|
| `https://api.thestrongrope.com` | the API (store builds 2.0.0 and later, and the web app) |
| `https://mobile-api.thestrongrope.com` | the same API, for builds older than 2.0.0: they only learn that they must update |
| `https://app.thestrongrope.com` | the web app |
| `https://account.thestrongrope.com` | answers 302 to the web app, the path kept |
| `https://thestrongrope.com`, `www` | the public website; it also forwards `/api/v1/` to the API |

Everything is one Dokploy project, **TSR**, on one server. The stack named **`app`** is this repository. The stack named
**`account`** is the old PHP system: its four writers are stopped, its MariaDB still runs as the record of the old side.
DNS and certificates are at Cloudflare; no DNS record needs touching.

What you need, from the owner and never from this repository: a Dokploy login, the GitHub repository, and for server
commands the server's SSH key. No password or key is written in any file here.

## Is it working? (read-only, any time)

1. `https://api.thestrongrope.com/health` answers `{"status":"ok"}`.
2. `https://api.thestrongrope.com/app-version` answers `minimumBuild` 31 for `android` and `ios`.
3. `https://app.thestrongrope.com/` and `https://thestrongrope.com/` open.
4. GitHub, Actions, **outside-check**: it asks 1 and 3 every 15 minutes and mails the owner when one fails.
5. Dokploy, stack `app`, **Containers**: `api`, `workers`, `app`, `site`, `db`, `notifier`, `elasticsearch`, `embeddings`,
   `gotenberg`, `db-backup` and `db-backup-offsite` are running. `migrate`, `db-role`, `content-load` and `site-build` have exited: they run
   once at each deploy and that is right.
6. Dokploy, stack `app`, **Logs**, container `workers`: the line `Worker mode: running ...` names the workers of
   "The workers" below, and no error follows it.

## A member's account was taken over

Besides the Firebase account, end what the taker may have connected: Me, **Connected apps**, as a super admin, and disconnect every app of that member. A new password or a disabled Firebase account does not do it. To stop every AI app at once, empty `TSR_CONNECTOR_USERS` and redeploy (the owner's word).

## Never

- **Never press Deploy, Rebuild or Start on the `account` stack.** It would start PHP's writers on the old database.
- **Never load, seed or reset production's database**, and never run a contract script (Hurl) or Patrol's writing journeys
  against it. It holds the real members' data.
- **Never change `TSR_WORKERS` or call a route that sends to members without the owner's word.** The sending workers are
  on: what is queued reaches real phones and real teachers.
- **Never open or screenshot the Environment tab for someone else**, and never paste a setting's value anywhere.
- **Never merge to `main`, push a tag or publish in a store without the owner's word** (`docs/release.md`).

## The workers

`TSR_WORKERS` on the `app` stack (Environment tab) is one comma-separated line. On 13 Dec 2026 it should read:

```
library-search-feed,search-feed,push-drain,class-schedules,whatsapp-reminders
```

| Worker | Does | When it is missing |
|---|---|---|
| `library-search-feed` | fills article and lecture search | Library search finds nothing new |
| `search-feed` | fills the app's search of classes, teachers, guides, students and subscribers; a full pass at start, then every 10 minutes | search in the app finds none of those |
| `push-drain` | sends queued push notifications to phones | no push arrives |
| `class-schedules` | queues the scheduled class notifications and reminders | no class reminder |
| `whatsapp-reminders` | sends the weekly WhatsApp reminders to teachers through the gateway | no WhatsApp reminder |

Not on that list yet: `event-calendar-import` (hourly read of the event calendar's source). It is added only after the
release that knows the name is deployed, on the owner's word (`docs/deployment.md`, "Settings").

A change of the line takes effect only after **Deploy** on the `app` stack. An unknown name stops the container.

## After every deploy of the `app` stack

A deploy happens when a release is merged to `main` (the `images` workflow calls Dokploy) or when Deploy is pressed.
The API is replaced in about a minute. Then:

1. Run "Is it working?".
2. Open `https://thestrongrope.com/video-guides/mcq-conduction-guide.mp4`: it must play. The site only redirects to the
   content host, which a deploy does not touch (`docs/deployment.md`, "Media that is not in the repository"). A "not found"
   means the file is missing on the content host: put it back with the command there.
3. Dokploy, stack `app`, Logs, container `notifier`: `[baileys] connected`. If it asks for a QR code instead, see below.

## When something fails

| What you see | Look at | Do |
|---|---|---|
| The app or web app says it cannot reach the server | `/health`; Dokploy, stack `app`, Containers | A stopped `api` or `db`: press **Deploy** on the `app` stack (not Rebuild). Still down: read the `api` and `migrate` logs and call the owner |
| Members on an old build see no update screen | `/app-version` on `mobile-api.thestrongrope.com` | It must answer 31. The number is in `domains/platform/app_versions.json` and changes only by a release |
| Search in the app finds no class, person or guide | the `workers` log line | `search-feed` missing from `TSR_WORKERS`: "The workers" above |
| No push notifications | the `workers` log for `PushDrain` warnings | A warning that the sender is not configured means the Firebase service account setting is missing: the owner's to set |
| WhatsApp reminders stopped | the `notifier` log; the WhatsApp admin screen of the app | Disconnected: the owner or a super admin links the device again by QR code in the app (`docs/deployment.md`, "The WhatsApp device") |
| The event calendar is empty or out of date | the `workers` log for `Event calendar import: kept the last list: <cause>`; the row of `content.event_calendar` | The import is failing when `last_failure_at` is later than `accepted_at` (or `accepted_at` is empty); `last_failure_cause` says why. No row at all: the worker has not run; check the `Worker mode: running ...` line. The last good list stays on screen. The fix is in the calendar's source. If the corrected list is then refused as "under half ... of the last list", see "A wrong calendar list was accepted". Nothing alerts anyone |
| The MCQ video answers "not found" | was there a deploy? | step 2 of "After every deploy" |
| The website or a Library screen is empty | `https://thestrongrope.com/api/v1/articles` | Not JSON: the `site` or `api` container; Deploy on the `app` stack |
| A notice that the backup check is down | the logs of `db-backup-offsite` and `db-backup` | `db-backup: FAILED`: the dump itself fails; call the owner. `db-backup-offsite: FAILED`: the lines above it say why (the token, the bucket, a copy that differs). Remove nothing in the bucket |
| Data looks wrong or lost | do not change anything | Call the owner. The backups are in the volume `db-backups` on the server, one a day, 14 days; restoring is `docs/deployment.md`, "Backups", and is done only on the owner's word |

Going back to PHP is not possible once members have written to the new side (`docs/specs/cutover/plan.md`, decision 6):
problems are fixed forward.

## A wrong calendar list was accepted

A list with far too many events or month starts can pass every rule. The corrected list is then under half of it and is
refused at every read, so members keep the wrong one. **This writes to production: do it only on the owner's word.** In
this order:

1. Fix the calendar's source.
2. Confirm that the live file (`https://calendar.thestrongrope.com/events.json`) is right.
3. On production's database, set the stored list aside:

   ```sql
   update content.event_calendar set document = null where id = 1;
   ```

4. Restart the `workers` container of the `app` stack at once: the import runs at start. From step 3 until it succeeds,
   members get an empty calendar list.
5. Check the `workers` log and the row: `accepted_at` is new and `document` is filled.

## Known on 13 Dec 2026

- Not yet seen working by anyone: a push arriving on a phone, a WhatsApp reminder going out, the update screen on a phone
  with an old build. A report of any of the three is useful either way.
- `https://account.thestrongrope.com/guide.php?guide=<slug>` forwards to the web app; whether the guide then opens was not checked.
- Changing the minimum build needs a release, about ten minutes, because the file is inside the API image.
- The backups are on the same server as the database, with no copy elsewhere and no notice when one fails, until the owner sets the six
  `TSR_BACKUP_` settings (`docs/deployment.md`, "Backups"). The log of `db-backup-offsite` says `OFF` until then.
- The PHP stack's `mysql`, `elasticsearch` and `redis` containers still run and are left alone.
