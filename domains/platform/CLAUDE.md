# domains/platform/

The domain for things every member touches but no other domain owns: health, feedback, app version,
release notes, geo (countries, postal codes, cities), lookups, the audit log, the delivery queue and report downloads.
This is the **one implemented example**: copy its layout when you build another domain (`domains/CLAUDE.md`).

## Status

Every platform operation is built (`api/Planned.cs` is gone).

| Slice | Route | State |
|---|---|---|
| `health` | `GET /health` | built; process is up, does not check the DB |
| `submit-feedback` | `POST /feedback` | built; mirrors the PHP route in tsr-account |
| `admin-feedback-list`, `admin-feedback-mark` | `GET /admin/feedback`, `POST /admin/feedback/{id}/handle` and `/unhandle` | built (issue 168); `feedback:review`; mirrors PHP `feedback_admin.php`; shared reads and rules `api/domain/FeedbackReview.cs`. Handle can tell the sender (issue 437, not PHP): texts `api/domain/FeedbackReply.cs`, delivery through the port `IFeedbackNotice` |
| `admin-feedback-start`, `my-feedback` | `POST /admin/feedback/{id}/start` and `/unstart`, `GET /feedback` | built (issue 459, not PHP); the state of an item (`api/domain/FeedbackState.cs`: worked out, never stored) and a member's own list; tests `db/tests/FeedbackStateTests.cs`, `spec/tests/feedback-state-new-api.hurl` |
| `admin-feedback-record`, `admin-feedback-members` | `POST /admin/feedback`, `GET /admin/feedback/members` | built (issue 460, not PHP); a WhatsApp request stored as the asker's feedback, with a message to them; reading and texts `api/domain/FeedbackRecord.cs`, who has an account `api/domain/FeedbackMembers.cs`, the lock shared with account deletion `api/domain/FeedbackLock.cs`; tests `db/tests/FeedbackRecordTests.cs`, `spec/tests/feedback-record-new-api.hurl` |
| `app-version` | `GET /app-version` | built; public; reads a JSON file, fails open; same answers as PHP |
| `release-notes` | `GET /release-notes` | built; public; same file and rules |
| `geo-countries`, `geo-postal`, `geo-cities` | `GET /geo/countries`, `POST /geo/postal`, `POST /geo/cities` | built; signed in, rate limited |
| `admin-access-log`, `admin-access-log-download` | `GET /admin/access-log`, `.../download` | built; `audit-log:read`; shared query `api/domain/AccessLog.cs` |
| `lookups` table, public `Lookups` and `Geo` read interfaces | - | built (no route); `membership` uses them |
| `ReportExport` (public): xlsx and PDF report downloads for every domain | - | built; no route of its own; 16 `DownloadAsync` callers: 12 classes, 3 membership and 1 platform route (the access log) |
| Tables `admin_access_log`, `genders`, `languages`, `outbound_messages` | - | built (tables only, no route; migration `AddQueueAndLookupTables`) |

## What it owns

- Tables `feedback`, `geo_countries`, `geo_postal_codes`, `geo_cities`, `lookups` (the 7 class request lists, 72 options, seeded from PHP), in schema `platform` (`api/PlatformContext.cs`; migrations in `api/Migrations/`).
- Table `report_runs` (migration `AddReportRuns`): append only, one row per saved report that answered (user id, report key and version, kind, gender, level, searched, rows, time, and `class_id` for a question about students of one class; never the search text or a name). Written and erased through the commands below; `domains/reporting` is its caller.
- Tables `made_reports` and `made_report_versions` (migration `AddMadeReports`): the reports people make and each version of them (maker, shared, short name, app, title, definition as JSON, who changed it). Table `report_questions` (migration `AddSavedQuestions`): the questions members asked through an AI app, never an answer; one row for each different question of a person; a question about a student can be given a short name and days (migration `NameReportQuestions`). What a definition means is `reporting`'s. Written, read and erased through `MadeReports`.
- Table `connected_changes` (migration `ConnectedChanges`): the proposed and made changes of connected AI apps, written, read and removed through `ConnectedChanges` (`api/ConnectedChanges.cs`); what a change is belongs to the domain that makes it, and its lines are `{text, old, new, members}` so that account deletion finds the member. A transaction that proposes or makes one takes `HoldAsync` before any other lock, and account deletion `HoldForErasureAsync` before any lock on the member (advisory class 7400004).
- Table `report_messages` (migration `AddReportMessages`): one row per WhatsApp message opened from a saved report (opener's user id, teacher's member number, class, report key, time; never the number or the text).
- Permissions `feedback:create:self`, `feedback:review:all` (seeded by access's first migration; the catalog itself belongs to `access`). `feedback:review` also counts for the Manage tab (`PermissionsSnapshot.AdminModulePermissions`, PHP does not have it).
- As platform tables with no domain: `outbox`, `outbound_messages`, `admin_access_log` (PHP's `schema_migrations` is not ported: EF's history tables replace it). `outbox` holds domain events and is written inside the caller's transaction by `shared/api/Outbox.cs`; `outbound_messages` is the delivery queue (push, WhatsApp, search), its `payload` JSON kept as text.
- `genders` and `languages` are their own tables here, not rows of `lookups`: other tables store their ids, so a straight copy is simpler (design decision 5).
- The geo tables hold public GeoNames data (CC BY 4.0), never member data; the dev seed holds a small synthetic set (`db/synthetic/geo-fixtures.sql`, shared with the PHP parity stack). The full GeoNames loader is not built.
- `feedback.user_id`, `handled_by` and `recorded_by` are plain integers (no foreign key to identity, rule 3).

## Public routes (no sign-in), and why

`GET /app-version` and `GET /release-notes` are marked `security: []` in `api.yaml` (domains/CLAUDE.md rule 4): an app
build old enough to need updating may hold an expired token, so the update prompt must not need one (PHP's reason,
kept). They return only the contents of one catalog file (setting `TSR_APP_VERSIONS_FILE`): no member data. Both fail
open: a missing or half-edited file gives permissive defaults, never an error. Details: `capabilities/app-version.md`.

## Geo: the written exception to "every text column is citext"

Three columns (`geo_countries.name`, `geo_postal_codes.postal_code`, `geo_cities.name`) use the ICU collation `geo_ci_ai`
(`und-u-ks-level1`, nondeterministic: ignores case AND accents, as MariaDB's collation did), because the lookups must
find "Zürich" for "zur" and sort accented names among plain ones. PostgreSQL 18 limits: no ILIKE, regex or
`starts_with` on these columns; LIKE and indexes work. Proof: `docs/specs/initial-build/phase-3-collation-proof.md`;
guard test `db/tests/SchemaGuardTests.cs`. The collation lives in schema `public` (a column definition names it
unqualified). The geo rate limit (60 calls a minute per member, bucket `geo`) is `MemberRateLimit` in `shared/api` (in
memory, per process); `GeoGate` supplies the limit and the wording.

## Published commands

Static methods of `PlatformCommands`; the doc comment of each states its SQL and PHP source.

- `RecordAdminAccessAsync(httpContext, userId, token, roleId, ct)` (`api/PlatformCommands.cs`): PHP's `api_log_admin_action`. One `admin_access_log` row for a caller whose role is 1, 3, 4, 5 or 7. It finds the `NpgsqlDataSource` in the request's services and commits at once on its own pooled connection, so it is never part of the caller's transaction. A failed write is logged (Warning, no request values) and never fails the request; a cancelled one is not caught. Used by `classes` and `notifications`; proved by `db/tests/AdminAuditTests.cs`.
- `RecordReportRunAsync(httpContext, ReportRun, ct)`: one `report_runs` row, committed at once as the audit row; a failed write is logged without values and never fails the report; no row for an account that is gone or anonymised (read from `identity.v_users`). Used by `reporting`. `EraseReportRunsAsync(tx, userId, ct)`: account deletion (`identity`). Proved by `db/tests/SavedReportTests.cs`.
- Table `report_history` (migration `AddReportHistory`): one row for each run of a person (report key, filters, search, dates, number of rows, app, time; never the rows). Written, read and removed through `ReportHistory`.
- `ReportHistory` (`api/ReportHistory.cs`): record, list and remove the runs. Writing and removing an entry take the maker lock of `MadeReports`; a run waits for it 2 seconds at most, and a failed write is logged without values and never fails the report. In TSR a change of filters within a minute replaces the last run. Proved by `db/tests/ReportHistoryTests.cs`.
- `MadeReports` (`api/MadeReports.cs` and `MadeReports.Questions.cs`, its own class): save, change, name, share, delete, find and list the reports people make, and keep, list and remove their questions; it takes who may do what from its caller, `reporting`, and only checks whose a report is and whether it is shared. Saving and keeping a question take the advisory lock 7400003 by maker: the limit per person, one row per question, and no row for a deleted account. The unique indexes decide who gets a short name. A person's short names are unique across reports and questions, checked both ways under that lock. `EraseAsync(tx, userIds, token)`: account deletion (`identity`), same lock; it also removes questions that hold the erased member as the student, and the history. Deleting a question or a made report removes its owner's runs of it. Proved by `db/tests/MadeReportSavingTests.cs`.
- `ReportMessages` (`api/ReportMessages.cs`, its own class): `OpenAsync` records an opening in one transaction under advisory locks (class 7400001 by opener, then 7400002 by teacher): the hourly limit, and no row for a deleted account. `LastOpenedAsync` answers the latest opening of 7 days per class for its present teacher. `EraseAsync(tx, userIds, token)`: account deletion (`identity`), same locks in the same order. Used by `reporting`; proved by `db/tests/ReportMessageTests.cs`.
- `QueueMessagesAsync` (queues `outbound_messages` rows, sends nothing; used by `notifications`), `EraseFeedbackAsync` (takes the lock on the user's feedback, advisory class 7400003, that a recording holds; also empties the pushes that quote the feedback) and `RedactRecipientsAsync` (account deletion; used by `identity`): same file.
- `ClaimMessagesAsync`, `MarkSentAsync`, `MarkFailedAsync`, `ReleaseMessageAsync`, `MarkDeadAsync` (`api/PlatformCommands.Queue.cs`): the delivery queue, below. Used by `notifications` (the push drain); proved by `db/tests/TestPushDrainTests.cs`.

- `FeedbackChanges` (`api/FeedbackChanges.cs`): listing, previewing and making changes of feedback on the caller's `DbTx`, for a connected AI app (`reporting`). The writes are those of the routes (`api/domain/FeedbackWrites.cs`), the values read by their readers (`FeedbackSteps.cs`), the lines `FeedbackLines.cs`. Proved by `db/tests/ConnectorFeedbackTests.cs`.

**The port platform declares:** `IFeedbackNotice` with `FeedbackNotice` (`api/IFeedbackNotice.cs`): tells a member that their feedback is handled, or that their WhatsApp request was recorded (`Recorded`), on the caller's `DbTx`. Notifications supplies it (it already references platform, so platform
cannot call it). The default throws, so an item is never marked told, or recorded, when nothing was sent.

**The delivery queue for a worker** (column `outbound_messages.claimed_at`, migration `AddOutboundClaimedAt`). Each
command takes the `NpgsqlDataSource` and runs ONE statement on its own pooled connection, outside a transaction, so it commits at once (a claim is stored before anything is sent; a
claim is two statements, each committed); the clock is passed in. Decisions that differ from PHP:

- A row left `sending` with `claimed_at` older than 10 minutes (`ClaimLease`) is reclaimed. PHP leaves a crashed claim stuck for ever; we reclaim it and accept a rare duplicate (the owner's decision). A `sending` row with no `claimed_at`, from before the column, is never reclaimed.
- A stale `sending` row that has already used its 5 attempts becomes `dead` with `reclaim_exhausted` instead of being claimed again.
- Every result command is guarded on `status = 'sending'` AND the `attempts` the claim returned, so a worker whose row was reclaimed changes nothing (false or null).
- `error` holds a short reason code only.

The backoff (60, 300, 900, 3600 s; dead after the 5th) and the rest: the doc comments in `api/PlatformCommands.Queue.cs`.

## Report downloads (`ReportExport`)

PHP's `ReportExportModel` and `api_send_report_download`, one public class (`api/ReportExport.cs`; with `ReportFormat` and `ReportSection(heading, headers, rows)`). The report downloads of every domain go through it.

A download route calls `ReportExport.TryGetFormat` (and passes `ReportExport.FormatRefusal` as `RequireMember(precheck:)`, so a bad `?format=` is 422 BEFORE the sign-in, as PHP), then `export.DownloadAsync(format, title, sections, filenameBase, ct)`, which answers 200 with PHP's headers (`attachment; filename="X.xlsx"`), or 503 `{"detail": ...}` when the PDF renderer is down (PHP has no such answer). A file name is cut to letters, digits, space, `.`, `_`, `-`.

- **xlsx**: our own writer, no library (`api/domain/ReportXlsx.cs`, fixed XML texts in `ReportXlsx.Parts.cs`): nine parts into a `ZipArchive` through `XmlWriter`, two passes over the sections. Layout as PHP; ints and floats are numbers, everything else text (so a leading `=` is text, never a formula). Column width = longest line in the column + 2, at most 255 (no font is measured). The three differences from PHP: a cell cut at 32767 characters, control characters dropped, an empty sheet name is "Report". ClosedXML and the Open XML SDK are in the test projects only, as readers; `hosts/api/tests/NoSpreadsheetLibraryTests.cs` fails if the API carries one again (a library raises trim warning IL2090 in a native build).
- **PDF**: `domain/ReportHtml.cs` builds the page PHP gave Dompdf with every value HTML-encoded and no external resource; `domain/GotenbergRenderer.cs` posts it to Gotenberg (A4 landscape, 60 s, 50 MB) through the one boundary interface `IPdfRenderer` (internal; the db tests swap it for a fake).
- Setting `TSR_GOTENBERG_URL` is **required**: the API refuses to start without an http(s) URL (the `--migrate` job needs none). The compose service `gotenberg` (image `gotenberg/gotenberg:9-chromium`, which may fetch no address, no published port, curl healthcheck) is in `docker-compose.dev.yml`.
- Tests: `domain/ReportXlsx.Tests.cs`, `ReportHtml.Tests.cs`, `GotenbergRenderer.Tests.cs`, `GotenbergSettings.Tests.cs`, `api/ReportExport.Tests.cs`; `hosts/api/tests/GotenbergSettingTests.cs`; the real renderer is proved by the Hurl download files on the test stack. Notes: `docs/specs/initial-build/fill-b5d-notes.md`.

## Public read interfaces

`Geo` (`HasCountriesAsync`, `CountryByNameAsync`, `ByPostalCodeAsync`, `FromPostalCodeAsync`, with `GeoCountryInfo` and `GeoPlace`) is the one geo lookup code: the postal code slice answers from it and `membership` validates a profile with it. A missing geo table answers "nothing" (logged), as PHP. `Lookups.LabelsAsync(type)` returns the active labels in display order and throws for an unseeded type (PHP `labelsOrFail`).

## Dependencies

`access`, `membership`, `identity` (`PlatformModule.Dependencies`). `access`: feedback (`Permissions.CanAsync(caller, "feedback:create", AccessTarget.None, ct)`; an action has no scope) the access log (`audit-log:read`) and the feedback review (`feedback:review`). `membership` and `identity` are read through their views only: by the access log (`membership.v_members` for the name, `identity.v_users` for the email) and by the feedback review (`membership.v_members` for the sender, `identity.v_completed_deletions` for a completed deletion, `identity.v_users` for who has an account). The app-version, release-notes and geo slices check no permission (PHP does not either: geo is open to any signed-in member). The caller comes from `identity`'s middleware through `HttpContext.GetCaller()`; that is shared plumbing, not a dependency.

## Where things are

| Need | File |
|---|---|
| What a capability does today | `capabilities/*.md` |
| Words to use (Feedback, Client id, Replay ...) | `spec/glossary.md` |
| The HTTP contract, field shapes and limits | `spec/api.yaml` |
| Behaviour over HTTP, any implementation | `spec/tests/*.hurl` (needs the test stack up) |
| The same contract on the new API or on the PHP parity stack | `tools/platform-contract.sh test` or `parity` |
| Module: registration, routes, dependencies | `api/PlatformModule.cs` |
| One use case end to end | `api/features/submit-feedback/SubmitFeedback.cs` |
| App version and release notes rules (the catalog file) | `api/domain/AppCatalog.cs`, `AppCatalogSource.cs` |
| Geo rules (body, fields, postal tries, LIKE, entities, rate limit) | `api/domain/Geo*.cs`, `PhpText.cs` |
| Report downloads (xlsx, PDF) | `api/ReportExport.cs`, `api/domain/ReportXlsx.cs`, `ReportHtml.cs`, `GotenbergRenderer.cs` |
| The feedback review (list and marks; limits, order, former members) | `api/domain/FeedbackReview.cs`, `api/features/admin-feedback-list/`, `api/features/admin-feedback-mark/`; tests `db/tests/FeedbackReviewTests.cs`, `spec/tests/feedback-review.hurl` (run by `tools/contract-edge.sh`) |
| Rules shared by slices | `api/domain/` (`ClientId`, `FeedbackText`) |
| The feedback screen (Flutter) | `app/lib/features/submit_feedback/` |
| Background notes (the access log) | `docs/specs/initial-build/lane-small-notes.md` |

## Events

Written to the `outbox` table in the same transaction as the change (`shared/api/Outbox.cs`).
Nothing relays or reads them yet (the relay comes with the foundation step), so this table replaces an AsyncAPI file
until a consumer exists. Payloads are camelCase JSON, like the API, and carry ids, never member text.

| Event type | When | Payload |
|---|---|---|
| `platform.feedback_submitted` | A new feedback row commits, sent by the member or recorded for them (`userId` is the member). A replay of the same `clientId` publishes nothing. | `feedbackId` (int ≥ 1), `userId` (int ≥ 1, `users.id`), `submittedAt` (UTC date-time, the API's clock) |

## Rules specific to this domain

1. **Feedback text counts Unicode code points**, like PHP `mb_strlen`, so both implementations
   accept and refuse the same messages. Do not switch to `string.Length` or grapheme counts.
2. **A replay is not a duplicate.** Same member + same `clientId` returns the stored id with 201.
   The unique key `(user_id, client_id)` is what makes this safe under concurrent sends.
3. **Events carry no message text.** `FeedbackSubmitted` has ids and a time only; the text is
   member content and stays in the `feedback` table.
4. If you change a limit, an error or a field, change `spec/` and `spec/tests` in the same edit,
   and check the PHP route still passes the contract tests.

## Checks

```
dotnet test domains/platform/api/tests            # unit
dotnet test db/tests                              # feedback row + outbox row in one transaction (Docker)
hurl --test --variable base_url=http://localhost:8089 --variables-file build/test/token.vars domains/platform/spec/tests/submit-feedback.hurl   # contract, test stack up (:8089)
flutter analyze domains/platform/app && (cd domains/platform/app && flutter test)
```

## Published views (rule 2; migrations `PublishedViews` and `PublishLinkBlockers`, read-only to the API role)

| View | Columns | Known readers |
|---|---|---|
| `v_genders` | id, name | classes (class header, join preview) |
| `v_languages` | id, name (languages not soft deleted, as PHP's reference_list; migration `PublishLanguages`) | assessment (the quiz city statistics), classes (the MCQ lookup) |
| `v_link_blockers` | token (null), user_id, source: one row per non-null `feedback.user_id` (any state; migration `PublishLinkBlockers`) | classes (the extra-student link, issue 169) |
