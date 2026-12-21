# WhatsApp reminders

Owner domain: `notifications` · Status: partial (built and tested against a stub gateway; no real WhatsApp send and no session move yet)

## 1. Purpose
Each week the teachers who have not recorded their class conduction get a WhatsApp message listing the dates. Admins set who gets which reminder and when, can start a run by hand, read the history and send a test message. The Node service (Baileys) holds only the WhatsApp session and sends one message at a time; every rule and every table is here (issue 248).

## 2. Actors and scope
- **Actors:** an admin holding `whatsapp:manage`; the worker `whatsapp-reminders`; the gateway (`hosts/notifier`); teachers (receivers).
- **In scope:** the reminder settings, the runs and their messages, the due check, the sending window, the once-a-day rule, the ten `/admin/whatsapp/*` routes.
- **Out of scope:** the queued-message drain (`drain_whatsapp.php`: nothing queues WhatsApp messages); moving the live WhatsApp session; hosting; the gateway's own requirements (WA-R1 to R3 are in `hosts/notifier`).

## 3. Requirements (current behaviour)
| ID | Requirement (EARS, one behaviour) | Rationale | Priority | Verification: method, location |
|---|---|---|---|---|
| WA-R1 | The gateway SHALL serve `GET /status`, `GET /qr`, `POST /relink`, `POST /logout`, `POST /send`, `GET /healthz` and hold no database connection | the session is the only thing that cannot move | Must | Test: `hosts/notifier` (`node --test`); not in this domain |
| WA-R2 | WHEN `NOTIFIER_DISABLE_WHATSAPP` is set THEN the gateway SHALL start without a WhatsApp session | test stacks never link or send | Must | Test: `hosts/notifier`; the Hurl lane below |
| WA-R3 | The production stack SHALL run the gateway with its session files on a volume and no published port | `docs/deployment.md` | Must | Inspection: compose files |
| WA-R4 | WHEN a reminder is enabled and scheduled, and its weekday and send time (in its zone) fell within the last two hours, and no scheduled run started since that slot THEN the worker SHALL start one run | PHP `reminderschedule.php` dueSlot | Must | Test: `db/tests/TestWhatsAppRemindersTests.cs` `A_due_reminder_sends_once_...`, `A_reminder_that_is_not_due_...`; `ReminderDue.Tests.cs` |
| WA-R5 | A run SHALL compute its window as the notifier did (`window.js`, with the rewind marker), read the missing-conduction messages of the reminder's settings through the report port that `classes` supplies, and send one message per number through the gateway, one at a time with a pause | the report is classes' rule, shared with its HTTP route | Must | Test: `TestWhatsAppReportSupplyTests` `A_due_reminder_sends_through_the_gateway_the_messages_the_http_route_lists_...`; `TestWhatsAppRemindersTests` `A_rewind_marker_anchors_...`; `ReminderWindow.Tests.cs` |
| WA-R15 | IF the report cannot be read (no supplier, or a window `classes` refuses: over 366 days) THEN the run SHALL end `failed` with that text and send nothing | no silent failure, never a throw out of the worker | Must | Test: `TestWhatsAppReportSupplyTests` `A_window_classes_refuses_...`; `TestWhatsAppRemindersTests` `Without_a_report_supplied_...` |
| WA-R6 | A number that already has a sent message today (the day of `TSR_NOTIFIER_TZ`) SHALL be skipped | no teacher is messaged twice in a day | Must | Test: `TestWhatsAppRemindersTests` `A_number_already_sent_to_today_is_skipped_...` |
| WA-R7 | A dry run SHALL send nothing and record what would have been sent | admins preview | Must | Test: `TestWhatsAppRemindersTests` `A_dry_run_sends_nothing_...`; `TestWhatsAppRoutesTests` `A_run_is_a_dry_run_unless_...` |
| WA-R8 | Only one run SHALL be in flight at a time, also across processes | the gateway sends one session's messages | Must | Test: `TestWhatsAppRemindersTests` `Two_ticks_at_once_...`, `A_requested_run_is_queued_...`; `TestWhatsAppRoutesTests` `A_switched_off_reminder_is_409_...` |
| WA-R9 | IF a run is left `running` by a stopped process THEN the worker SHALL mark it failed | no run stays "running" for ever | Must | Test: `TestWhatsAppRemindersTests` `A_run_still_running_that_no_process_holds_...` |
| WA-R10 | The worker `whatsapp-reminders` SHALL run only in worker mode when named in `TSR_WORKERS`, and is never named on the dev stack | it sends to real teachers | Must | Inspection: `CLAUDE.md` (Stacks), the compose comments, `domains/notifications/CLAUDE.md` |
| WA-R11 | The ten `/admin/whatsapp/*` routes SHALL keep their paths, the permission `whatsapp:manage`, statuses and answer shapes; the six that are not link routes SHALL read and write this domain's tables | the store apps call them | Must | Test: `TestEdgeWhatsappTests` (access, link routes), `TestWhatsAppRoutesTests` (the six), `ReminderFields.Tests.cs`; Hurl `whatsapp-guards.hurl`, `whatsapp-routes-new-api.hurl` |
| WA-R12 | WHEN "Run now" is asked THEN the system SHALL answer 202 `{runId, dryRun}` with the id of a run it recorded as `queued`; the worker carries it out | the request must not hold an HTTP call for minutes | Must | Test: `TestWhatsAppRoutesTests` `A_run_is_a_dry_run_unless_...`, `A_run_for_an_id_that_names_no_reminder_...` |
| WA-R16 | WHILE a run is `queued` the routes SHALL show its status as `running` | builds in store poll only while `running` | Must | Test: `TestWhatsAppRoutesTests` `The_runs_list_is_newest_first_shows_queued_as_running_...`, `A_run_is_shown_with_its_error_...` |
| WA-R13 | WHEN a test message is asked THEN the system SHALL send it through the gateway at once and record it as a run of status `test` with its message; the number and the text SHALL be in no log line | audit trail without the weekly lineage | Must | Test: `TestWhatsAppRoutesTests` `A_test_message_goes_through_the_gateway_...`, `A_test_run_is_never_left_running_...`, `A_test_message_the_gateway_fails_...` |
| WA-R14 | IF a value of an edit breaks a rule of `ReminderFields` THEN the system SHALL answer 400 with its text and save nothing | a bad schedule would stop a reminder silently at send time | Must | Test: `ReminderFields.Tests.cs`; `TestWhatsAppRoutesTests` `A_value_the_rules_refuse_...` |
| WA-R17 | WHEN a message is about to go out THEN the run SHALL read the report again for that teacher (limit 60 seconds) and send the fresh text; IF nothing is pending any more THEN it SHALL record the message `skipped`; IF the read fails or times out, or the teacher's number changed, THEN it SHALL record the message `failed` with a plain reason, send nothing and go on with the next teacher | a teacher who filled the form during the run is not reminded (PCF-R4, `classes/capabilities/pending-form-reminders.md`) | Must | Test: `TestWhatsAppRemindersTests` `A_teacher_whose_forms_were_filled_after_...`, `A_re_read_that_fails_...`, `A_teacher_whose_number_changed_...` |

## 4. Quality requirements (ISO/IEC 25010)
| ID | Characteristic | Requirement (measurable) | Rationale | Priority | Verification |
|---|---|---|---|---|---|
| WA-Q1 | Security | A phone number, a message text or a QR is never logged; the QR is `no-store` and withheld after 60 seconds | member data, a live credential | Must | Test: `TestWhatsAppRoutesTests` (log capture), `TestEdgeWhatsappTests` |
| WA-Q2 | Reliability | A tick holds the run lock for its whole length; a second process does nothing | no double send | Must | Test: `TestWhatsAppRemindersTests` `Two_ticks_at_once_...` |
| WA-Q3 | Performance efficiency | Every list is bounded: reminders 200, runs 100, a run's messages 5000, a tick's requested runs 20 | bounded work | Must | Inspection: `WhatsAppAdminLedger.cs`; Test: `The_runs_list_never_holds_more_than_100_...` |

## 5. Rules and permissions
- All ten routes need `whatsapp:manage` (403 `You do not have permission to do that`), checked before any work. The link routes keep their `no-store`, their limits (90 a minute to read, 6 to change) and the audit row before a change.
- The report is classes' rule (`domains/classes/capabilities/missing-conduction-reminder.md`); here only its messages are read, through the port `IConductionReport`.

## 6. Interfaces
- **API:** `domains/notifications/spec/api.yaml`. Reminders `GET`, `PUT {id}`; run now `POST {id}/run`; runs `GET`, `GET {id}`; `POST test`; the four link routes pass through to the gateway. Dates are `...Z` UTC text, null for none; error bodies `{"detail": ...}`.
- **Gateway:** `INotifier` (`api/domain/INotifier.cs`): status, qr, relink, logout, send. Setting `TSR_NOTIFIER_URL`; absent means every call is "unreachable".
- **Report port:** `IConductionReport` (public, `api/domain/IConductionReport.cs`), supplied by `ConductionReportSupply` in classes.
- **Settings:** `TSR_NOTIFIER_TZ` (default `Asia/Kolkata`), `TSR_WORKERS` (`whatsapp-reminders`).
- **Hurl:** `tools/contract-edge.sh test` runs `whatsapp-guards`, `whatsapp-notifier-down`, `whatsapp-link-change-new-api`, `whatsapp-new-api`, `whatsapp-routes-new-api` against the synthetic test stack or a lane, where the gateway runs with WhatsApp off (a real send answers 409).
- **Events:** none.

## 7. Data
`notifier_reminders` (settings), `notifier_runs` (status `queued`, `running`, `completed`, `dry_run`, `failed`, `no_window`, `test`; the settings snapshot), `notifier_sent_messages` (number, name, excerpt of 500 characters, status, error). Phone numbers and names are personal data of teachers. No retention rule yet; account deletion does not touch them (`triggered_by` and `updated_by` hold member tokens).

## 8. Decisions in force
| ID | Decision | Reason |
|---|---|---|
| WA-D1 | The API owns the rules and tables; the gateway only sends | owner, 8 Dec 2026 |
| WA-D2 | The report is supplied by `classes` through a port, never read by SQL or a call between slices | classes lists notifications (a project cycle); the repo's own pattern (`IClassScopes`) |
| WA-D3 | A requested run is a `queued` row the worker takes; the table keeps `queued`, the routes say `running` | one-run-at-a-time across processes without holding a request; old builds poll `running` only |
| WA-D4 | The test message is sent from the route and recorded finished, never as `running` | the worker's recovery fails every `running` row |
| WA-D5 | A reminder's zone must be one this server reads (`WallClock.Zone`, case sensitive) | the worker has to read it |

Deviations from the old notifier: "Run in progress" is the ledger, not a flag in memory; "Run now" checks that the reminder exists before it checks for a run in flight (Node: the reverse); a failed run keeps its counts; the "not connected" text has a colon; "today" is the zone's real midnights; a number over 20 digits is unusable; a deleted reminder fails a requested run; failed messages hold the gateway's error text (300 characters); `teacher_token` is null; the HTML-entity decoding PHP applied to error and excerpt texts is dropped (they are stored as written); city, country, levels over their columns are 400 with a text, not a database error; PHP wrote a failed run when the notifier was unreachable, here an unreachable gateway is a failed message or a failed run.

## 9. Known limitations, gaps and open questions
- **Not proved:** a real send, the real WhatsApp session and its move; the worker against a real gateway; `whatsapp-routes-new-api.hurl` and the edited `whatsapp-notifier-down.hurl` have not been run (they need a synthetic stack).
- The run lock is held by one idle connection: if only that connection is cut mid-run a second process could start. One worker instance is the supported setup.
- The test message has no limit per member and no number allowlist (as PHP).
- A queued run waits for a worker: with none running, "Run now" records a run that stays `running` to the screen.
- The test record is written after the gateway answers: a process that dies between the two leaves a sent message with no record.
