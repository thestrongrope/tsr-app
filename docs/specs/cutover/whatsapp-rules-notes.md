# WhatsApp reminder rules: notes for the routes task (issue 248, WA-R4 to R10)

## What exists (all in `domains/notifications/api`, all internal)

| Name | Signature / role |
|---|---|
| `ReminderRuns.RequestRunAsync` (`workers/WhatsAppReminders.cs`) | `Task<Result<long>> RequestRunAsync(NpgsqlDataSource db, TimeProvider clock, int reminderId, bool dryRun, int triggeredByToken, CancellationToken ct)`. Success: the new run id (status `queued`). Failure `Error`: `ReminderRuns.NotFound` (Node 400), `SwitchedOff` (Node 409), `Busy` (a run is queued or running, Node 409). Sends nothing. |
| `WhatsAppReminders.TickAsync(ReminderDeps, ct)` | one worker tick: lock, recover, requested runs, due reminders. |
| `WhatsAppRunner.ExecuteAsync(deps, runId, reminderId, dryRun, ct)` | carries out one run on an existing `running` row. |
| `WhatsAppLedger` | the SQL (reminder reads, run rows, messages, sent-today, stale recovery). |
| `ReminderDue`, `ReminderWindow`, `ReminderMobile`, `NotifierGateway` (`domain/`) | pure rules. |
| `INotifier.SendAsync(mobile, text, ct)` | gateway `POST /send {mobile, text}`. |
| `IConductionReport` (`domain/`) | the seam to classes' report, default `NoConductionReport`. |
| `WhatsAppReminderWorker` | worker name `whatsapp-reminders`, once a minute, send pause 2 s. |
| setting `TSR_NOTIFIER_TZ` | default `Asia/Kolkata`, on `NotifierSettings.TimeZone`. |

## Run-request design

No migration. A requested run is a `notifier_runs` row with `status = 'queued'`, `reminder_id`, `dry_run`, `triggered_by` = the admin's token, `settings_snapshot`, `started_at` = request time. The column holds 20 characters and has no status check. The worker flips it to `running` when it starts it (`ClaimQueuedAsync`), so recovery (which fails every `running` row it finds under the lock) never touches a queued one. Scheduled runs have `triggered_by` null.

The "Run now" route must answer 202 `{runId, status}` from `RequestRunAsync` (status `queued`; the notifier said `running`). Map the failures as the notifier did: `NotFound` 400 "reminder_id is required and must name a reminder", `SwitchedOff` 409 `reminder "<name>" is switched off` (the route reads the name itself), `Busy` 409 "a run is already in progress".

**Flutter app** (`hosts/app/lib/features/admin`): `whatsapp_reminders.dart` `WhatsappRun.status` is free text; the history shows `#id . status` verbatim; `isRunning` is `status == 'running'` and the run screen polls only while it is true. So a `queued` run shows as the word "queued" and the run screen does NOT poll it (a user would have to reopen it). Either the route answers `running` for a `queued` row (zero app change), or the app treats `queued` as running (one line). I did not change either. Decide in the routes task.

## Deviations from the notifier / PHP (also in the class summaries)

- The report is read through `IConductionReport`, not in process from classes (see "Blocked" below).
- Failed run keeps the counts so far (Node reset them to 0). A recovered stale run gets counts from its recorded messages.
- "Not connected" text has a colon, not an em dash: `WhatsApp is not connected: link it from the admin screen before running.`
- "Today" for the once-a-day rule is the zone's real midnight to next midnight (Node used start + 24 h, an hour wrong on a daylight saving day). Zone setting `TSR_NOTIFIER_TZ`.
- A number over 20 digits is "no usable number" (column holds 20; Node's insert would have failed the run).
- A requested run whose reminder was deleted fails the run (Node left the placeholder `running`).
- "Run in progress" is the ledger (queued or running), so it sees another process; Node's was an in-memory flag.
- `teacher_token` on message rows is null (the report carries none; Node's report did not either).
- Failed message error = the gateway's own `error` text (cut to 300), else "The gateway answered N."; Node stored Baileys' message.
- PHP wrote a failed run when the notifier was unreachable; here an unreachable gateway is a failed message (send) or a failed run (the status check).
- Due check is PHP's `dueSlot` through `ScheduleNextRun.LatestSlot` (shared with the class schedule worker); a wall time a DST jump skips lands forward, as PHP's `setTime`.

## Lock and recovery

`pg_try_advisory_xact_lock(7300001, 1)` in one `DbTx` held open for the whole tick, doing nothing else (the run's SQL uses other pooled connections, so the worker holds two). Another holder: the tick returns `Busy` and writes nothing. Released on commit/rollback/process death. Not session-level: repo rules forbid raw commands outside `Db.cs`. Limit: if only that one connection is cut mid-run, a second process could start.

## Blocked: the report read (needs the caller's decision)

`ClassesModule.Dependencies` already lists `notifications` (classes calls `AnnounceAsync`), so notifications cannot list `classes` (project cycle; `ModuleBoundaryTests` reference check). I did not work round it. Proposal, the repo's own pattern (access `IClassScopes`, supplied by classes): make `IConductionReport`, `ConductionQuery`, `ConductionMessage` public (add them to `PublicSurfaceTests` for notifications), and in classes add an adapter that calls `ReportMissingConductionSlice.BuildAsync` and `services.Replace(ServiceDescriptor.Scoped<IConductionReport, ...>())` in `AddClasses`; the HTTP route keeps using the same `BuildAsync`. Two things the adapter must settle: (1) `MissingConductionRules.Window` refuses a window over 366 days with 422, and skipped weeks can widen the window past that (Node and PHP had no bound); (2) the route validates `levels`, `leeway` text; the adapter passes already-typed values, so it should call the rule helpers directly. Until then every run fails with "The missing-conduction report is not supplied to this process.", which is safe (nothing sends).

## Not done

- No route changes (the ten `/admin/whatsapp/*` routes still proxy to the old notifier); `TestEdgeWhatsappTests.FakeNotifier` only gained `SendAsync`.
- The classes adapter above; `docs/testing.md` still says "Not built: the WhatsApp reminder runner"; `docs/deployment.md`, compose files and `hosts/notifier` untouched (other agent).
- The `no_window` outcome is unit-tested only as `ReminderWindow.Between` (the formula cannot reach it), not through a run.
- Not verified against a real gateway or a real WhatsApp session.

## Routes task (9 Dec 2026): supersedes "Blocked" and "Not done" above

Done: classes supplies the report (`ConductionReportSupply`, `AddClasses`); `IConductionReport`, `ConductionQuery`, `ConductionMessage` are public and now answer a `Result` (a refusal is a failed run with its text, never a throw); the six routes read and write this side's tables; `INotifier` keeps status, qr, relink, logout, send; the proxy code is gone.

Deviations from the old behaviour:
- "Run now" checks that the reminder exists, then that it is on, then that no run is in flight (Node: in flight first). An id above the int range is "no reminder" (400).
- "Run now" answers `{runId, dryRun}` only (PHP's shape; no status field), so queued-as-`running` applies to the runs list and one run.
- Update: id too big for the table is 404 "reminder not found"; timezone must be one `WallClock.Zone` reads (case sensitive, Node: Intl); city, country, levels over their columns are 400 with a text (Node: 500); JSON arrays/objects as numbers are refused (JavaScript reads `[5]` as 5); no known key sent: nothing written, `updated_at` stays.
- Runs list: limit 0 is 10, the most 100 (Node's clamp), reminderId 0 is all; error text not in the list; HTML-entity decoding of error and excerpt (PHP) dropped.
- Test message: recorded after the send as one finished `test` run (Node opened a `running` run first, which the worker's recovery would fail); a gateway that cannot be asked is 502 "notifier unreachable" (Node: 409); a send the gateway refuses is 500 with its error text; a non-string or empty mobile or message is 400 "mobile and message are required" (the route forwarded "" and the notifier said so, same result).
- Test run in flight check uses the ledger (queued or running), as Run now.

Not done / not verified: Hurl was not run (needs a synthetic stack): `whatsapp-routes-new-api.hurl` (new; run by `tools/contract-edge.sh test`, fixtures added to `db/synthetic/edge-fixtures.sql`) and the trimmed `whatsapp-notifier-down.hurl` (its two link-503 cases moved to the new `whatsapp-notifier-down-php-only.hurl`, skipped on the test side). `whatsapp-link-change-new-api.hurl` (expects 502 on relink/logout 'with no notifier') was not touched and may be stale on a stack that runs the gateway: not checked. The worker host registers `AddClasses` (`hosts/api/HostServices.cs` line 67 is shared by every non-migrate mode), so worker mode gets the supplier. No real gateway or real send. The `no_window` outcome is still unit-tested only. The 'must prove' items that no longer apply to routes 1 to 6 (they call no notifier: timeout, 1 MB, 3xx, non-JSON answers, a notifier's 400/404/409/500 passing through) are dropped; the link routes keep theirs. PHP parity of the six was not run (they deviate by design). `db/synthetic/edge-fixtures.sql` is applied by no db test, so the new fixture SQL is unexecuted. Red was watched for the report supply; the route and rules tests were written before the code but first compiled after it (fake-interface changes), so their red is not recorded.

## Review fixes (9 Dec 2026): supersedes the "Hurl was not run" paragraph above

An unanchored QA and security review of the branch (no high or medium security finding) led to these changes:

- **"Run now" race.** `insert ... where not exists` alone let two requests at the same instant both queue a run. Migration `OneQueuedRun` adds the partial unique index `uq_notifier_runs_one_queued` (at most one `queued` row); `WhatsAppLedger.QueueRunAsync` answers a unique violation as a refusal. A scheduled run starting at the instant of a "Run now" is still possible and harmless (runs execute one after another under the run lock).
- **The pause** after a sent message now has a test (`TestWhatsAppRemindersTests`: awaited after a send, not after a failed or skipped message).
- **Hurl was run** on a synthetic lane. `whatsapp-routes-new-api.hurl` had never run: it assumed its two fixtures were the only reminders, but the synthetic seed has its own; it now picks its fixtures by name and asks the run list for its own reminder. `whatsapp-link-change-new-api.hurl` expected 502 "with no notifier"; every synthetic stack runs the gateway with WhatsApp off, so relink and logout answer 200 `{"ok":true}`; the file now expects that, then 429 on the 7th call. The 502 path stays proved in `db/tests/TestEdgeWhatsappTests.cs`.

Left open, by decision or for one:

- A reminder whose last completed run is more than 366 days old fails every run (classes refuses a window over 366 days; Node and PHP had no bound). Needs a rule: clamp the window, or a rewind marker made by an admin.
- The run lock lives on one connection; if the database cuts it (an idle-in-transaction timeout), a second worker process could send in parallel. One worker instance is the supported setup.
- A send whose answer misses the gateway's 30 s timeout is recorded `failed` though it may have gone out; a later run that day would message that number again.
- The test-message route has no rate limit (anyone with `whatsapp:manage` can send any text to any number; each send is recorded with `triggered_by`).
- A queued run stays queued when no worker is named, and blocks "Run now" and the test message until a worker runs.
