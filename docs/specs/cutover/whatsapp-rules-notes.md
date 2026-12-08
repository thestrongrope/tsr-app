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
